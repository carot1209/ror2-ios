// v14: đưa bộ nhớ của Unity sang vùng nhớ có file phía sau, để iOS không tính vào mức RAM làm app bị tắt.
// Bộ cấp phát lấy từ DOS2Swap.h của dự án DOS2 (đã chạy trên iPhone 11 Pro Max: ghi 32 MB, RAM bị tính thêm 0 MB).
//
// iOS tắt app khi phys_footprint chạm ~2.339 MB. Trang nhớ ánh xạ từ file (MAP_SHARED) không nằm trong số đó: khi thiếu RAM hệ điều
// hành ghi nó ra file rồi đọc lại, giống swap trên PC. Cái giá là khựng khi phải đọc lại, nên chỉ dùng khi RAM còn ít (R2SwapWants).
//
//  - Unity trên iOS cấp mọi khối qua MemoryManager::LowLevelAllocate/CAllocate/Reallocate/Free. tools/GameShell/doi_huong_malloc.py đổi
//    malloc/free/realloc/malloc_size của riêng file .o đó thành r2sw_* ở cuối file này. Heap C# (GC) và bộ nhớ Metal không đi qua đây.
//  - Khối <= 32 KB: 40 cỡ, mỗi cỡ chia từ trang 64 KB. Lớn hơn: cấp cả dãy trang 64 KB liền nhau.
//  - Đăng ký thêm một malloc zone, nên nếu nơi khác gọi thẳng free/realloc/malloc_size trên con trỏ này thì vẫn đúng.
//  - Hết chỗ, không tạo được file, hoặc tự đo thấy vẫn bị tính vào RAM: quay về malloc thường.
#import <Foundation/Foundation.h>
#include <errno.h>
#include <fcntl.h>
#include <mach/mach.h>
#include <malloc/malloc.h>
#include <os/lock.h>
#include <os/proc.h>
#include <pthread.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/mman.h>
#include <unistd.h>

#define kSwPage   65536u
#define kSwSeg    (64u << 20)
#define kSwMax    (1536ull << 20)
#define kSwPages  ((uint32_t)(kSwMax / kSwPage))
#define kSwSmall  32768u
#define kSwClasses 40
#ifndef F_SETPROTECTIONCLASS
#define F_SETPROTECTIONCLASS 64
#endif

enum { SW_FREE = 0, SW_SMALL = 1, SW_HEAD = 2, SW_BODY = 3 };
typedef struct { uint32_t next, prev, run; uint16_t used, cap, bump, freeHead; uint8_t cls, listed; } SwPage;   // next/prev/freeHead: +1, 0 = het
static uint8_t gSwState[kSwPages];
static SwPage gSwPg[kSwPages];
static uint32_t gSwList[kSwClasses];
static os_unfair_lock gSwLock[kSwClasses];                                    // = OS_UNFAIR_LOCK_INIT (0)
static os_unfair_lock gSwPageLock = OS_UNFAIR_LOCK_INIT;
static uintptr_t gSwBase = 0;
static size_t gSwCap = 0, gSwMapped = 0;                                      // byte
static uint32_t gSwHint = 0;                                                  // moi trang truoc day deu dang dung
static int gSwFd = -1;
static bool gSwapOn = false, gSwFull = false;
static int64_t gSwLive = 0;                                                   // byte dang cap

static inline bool SwapOwns(const void *p) { return (uintptr_t)p - gSwBase < gSwCap; }
static inline uint32_t SwClass(size_t n) {
    if (n <= 128) return n ? (uint32_t)((n + 15) / 16 - 1) : 0;
    uint32_t k = 63 - (uint32_t)__builtin_clzll(n - 1);
    return 8 + (k - 7) * 4 + (uint32_t)((n - 1) >> (k - 2)) - 4;
}
static inline uint32_t SwClassSize(uint32_t c) {
    if (c < 8) return (c + 1) * 16;
    return (5 + (c & 3)) << ((c - 8) / 4 + 5);
}
// Noi them vung nho, giu truoc cho trong tren dia de sau nay ghi ra khong bi loi. Goi duoi gSwPageLock.
static bool SwGrow(size_t need) {
    size_t n = need < kSwSeg ? kSwSeg : (need + kSwSeg - 1) / kSwSeg * kSwSeg;
    if (gSwFull || gSwMapped + n > gSwCap) return false;
    fstore_t fs = { F_ALLOCATEALL, F_PEOFPOSMODE, 0, (off_t)n, 0 };
    if (fcntl(gSwFd, F_PREALLOCATE, &fs) != 0 || ftruncate(gSwFd, (off_t)(gSwMapped + n)) != 0) { gSwFull = true; return false; }
    void *want = (void *)(gSwBase + gSwMapped);
    if (mmap(want, n, PROT_READ | PROT_WRITE, MAP_SHARED | MAP_FIXED, gSwFd, (off_t)gSwMapped) != want) { gSwFull = true; return false; }
    __atomic_store_n(&gSwMapped, gSwMapped + n, __ATOMIC_RELEASE);
    return true;
}
static uint32_t SwTakePages(uint32_t n, uint8_t kind) {                       // tra ve so trang + 1, 0 = het cho
    os_unfair_lock_lock(&gSwPageLock);
    uint32_t got = 0;
    for (int again = 0; again < 2 && !got; again++) {
        uint32_t end = (uint32_t)(gSwMapped / kSwPage), i = gSwHint, tail = 0;
        while (i < end) {
            if (gSwState[i] != SW_FREE) { i += gSwState[i] == SW_HEAD ? gSwPg[i].run : 1; continue; }
            uint32_t j = i;
            while (j < end && j - i < n && gSwState[j] == SW_FREE) j++;
            if (j - i == n) { got = i + 1; break; }
            if (j == end) tail = j - i;
            i = j;
        }
        if (!got && (again || !SwGrow((size_t)(n - tail) * kSwPage))) break;
    }
    if (got) {
        uint32_t i = got - 1;
        gSwPg[i].run = n;
        gSwState[i] = kind;
        for (uint32_t k = 1; k < n; k++) gSwState[i + k] = SW_BODY;
        while (gSwHint < kSwPages && gSwState[gSwHint] != SW_FREE) gSwHint++;
    }
    os_unfair_lock_unlock(&gSwPageLock);
    return got;
}
static void SwGivePages(uint32_t i) {
    os_unfair_lock_lock(&gSwPageLock);
    memset(&gSwState[i], SW_FREE, gSwPg[i].run);
    if (i < gSwHint) gSwHint = i;
    os_unfair_lock_unlock(&gSwPageLock);
}
static inline void SwLink(uint32_t c, uint32_t i) {
    SwPage *g = &gSwPg[i];
    g->prev = 0; g->next = gSwList[c]; g->listed = 1;
    if (g->next) gSwPg[g->next - 1].prev = i + 1;
    gSwList[c] = i + 1;
}
static inline void SwUnlink(uint32_t c, uint32_t i) {
    SwPage *g = &gSwPg[i];
    if (g->prev) gSwPg[g->prev - 1].next = g->next; else gSwList[c] = g->next;
    if (g->next) gSwPg[g->next - 1].prev = g->prev;
    g->listed = 0;
}
static void *SwapAlloc(size_t n) {
    if (n > kSwSmall) {
        if (n > kSwMax) return NULL;
        uint32_t k = (uint32_t)((n + kSwPage - 1) / kSwPage), i = SwTakePages(k, SW_HEAD);
        if (!i) return NULL;
        __atomic_add_fetch(&gSwLive, (int64_t)k * kSwPage, __ATOMIC_RELAXED);
        return (void *)(gSwBase + (size_t)(i - 1) * kSwPage);
    }
    uint32_t c = SwClass(n), sz = SwClassSize(c);
    os_unfair_lock_lock(&gSwLock[c]);
    uint32_t i = gSwList[c];
    if (!i) {
        if (!(i = SwTakePages(1, SW_SMALL))) { os_unfair_lock_unlock(&gSwLock[c]); return NULL; }
        SwPage *g = &gSwPg[i - 1];
        g->used = g->bump = g->freeHead = 0; g->cap = (uint16_t)(kSwPage / sz); g->cls = (uint8_t)c;
        SwLink(c, i - 1);
    }
    SwPage *g = &gSwPg[i - 1];
    uint8_t *base = (uint8_t *)gSwBase + (size_t)(i - 1) * kSwPage, *p;
    if (g->freeHead) { p = base + (size_t)(g->freeHead - 1) * sz; g->freeHead = *(uint16_t *)p; }
    else p = base + (size_t)g->bump++ * sz;
    if (++g->used == g->cap) SwUnlink(c, i - 1);
    os_unfair_lock_unlock(&gSwLock[c]);
    __atomic_add_fetch(&gSwLive, sz, __ATOMIC_RELAXED);
    return p;
}
static size_t SwapSize(const void *p) {                                       // 0 = khong phai dau mot khoi
    size_t off = (uintptr_t)p - gSwBase;
    if (off >= gSwCap) return 0;
    uint32_t i = (uint32_t)(off / kSwPage), in = (uint32_t)(off % kSwPage);
    if (gSwState[i] == SW_HEAD) return in ? 0 : (size_t)gSwPg[i].run * kSwPage;
    if (gSwState[i] != SW_SMALL) return 0;
    uint32_t sz = SwClassSize(gSwPg[i].cls);
    return in % sz ? 0 : sz;
}
static void SwapFree(void *p) {
    size_t sz = SwapSize(p);
    if (!sz) { fprintf(stderr, "[R2] file tam: tra con tro la %p, bo qua\n", p); return; }
    uint32_t i = (uint32_t)(((uintptr_t)p - gSwBase) / kSwPage);
    __atomic_sub_fetch(&gSwLive, (int64_t)sz, __ATOMIC_RELAXED);
    if (gSwState[i] == SW_HEAD) { SwGivePages(i); return; }
    SwPage *g = &gSwPg[i];
    uint32_t c = g->cls;
    os_unfair_lock_lock(&gSwLock[c]);
    *(uint16_t *)p = g->freeHead;
    g->freeHead = (uint16_t)(((uintptr_t)p - gSwBase) % kSwPage / sz + 1);
    if (!g->listed) SwLink(c, i);
    if (--g->used == 0 && (g->next || g->prev)) { SwUnlink(c, i); SwGivePages(i); }     // giu lai mot trang trong moi co
    os_unfair_lock_unlock(&gSwLock[c]);
}
static void *SwapRealloc(void *p, size_t n) {
    size_t old = SwapSize(p);
    if (n <= old && n >= old / 2) return p;
    void *q = SwapAlloc(n ? n : 1);
    if (!q) q = malloc(n ? n : 1);
    if (!q) return NULL;
    memcpy(q, p, old < n ? old : n);
    SwapFree(p);
    return q;
}
// ---------- Zone cho thu vien he thong ----------
static size_t zs_size(malloc_zone_t *z, const void *p) { (void)z; return SwapSize(p); }
static void *zs_malloc(malloc_zone_t *z, size_t n) { (void)z; return SwapAlloc(n); }
static void *zs_calloc(malloc_zone_t *z, size_t a, size_t n) { (void)z; void *p = SwapAlloc(a * n); if (p) memset(p, 0, a * n); return p; }
static void *zs_valloc(malloc_zone_t *z, size_t n) { (void)z; return SwapAlloc(n > kSwSmall ? n : kSwSmall + 1); }
static void zs_free(malloc_zone_t *z, void *p) { (void)z; if (p) SwapFree(p); }
static void *zs_realloc(malloc_zone_t *z, void *p, size_t n) { (void)z; return p ? SwapRealloc(p, n) : SwapAlloc(n); }
static void zs_destroy(malloc_zone_t *z) { (void)z; }
static kern_return_t zi_enum(task_t t, void *c, unsigned m, vm_address_t a, memory_reader_t r, vm_range_recorder_t v) {
    (void)t; (void)c; (void)m; (void)a; (void)r; (void)v; return KERN_SUCCESS;
}
static size_t zi_good(malloc_zone_t *z, size_t n) { (void)z; return n > kSwSmall ? (n + kSwPage - 1) / kSwPage * kSwPage : SwClassSize(SwClass(n)); }
static boolean_t zi_check(malloc_zone_t *z) { (void)z; return 1; }
static void zi_print(malloc_zone_t *z, boolean_t v) { (void)z; (void)v; }
static void zi_log(malloc_zone_t *z, void *p) { (void)z; (void)p; }
static void zi_lock(malloc_zone_t *z) { (void)z; }
static void zi_stat(malloc_zone_t *z, malloc_statistics_t *s) { (void)z; memset(s, 0, sizeof *s); }          // khong tinh vao "malloc dang dung"
static boolean_t zi_locked(malloc_zone_t *z) { (void)z; return 0; }
static malloc_introspection_t gSwIntro;
static malloc_zone_t gSwZone;

static double SwFootprint(void) {
    task_vm_info_data_t vm; mach_msg_type_number_t c = TASK_VM_INFO_COUNT;
    return task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&vm, &c) == KERN_SUCCESS ? (double)vm.phys_footprint / 1048576.0 : 0;
}
// Phan cua vung file dang nam trong RAM that / da ghi nhung chua luu ra file (MB)
static void SwapResident(double *res, double *dirty) {
    uint64_t r = 0, d = 0;
    vm_address_t a = gSwBase; vm_size_t sz = 0; natural_t depth = 0;
    while (gSwBase && a < gSwBase + gSwMapped) {
        vm_region_submap_info_data_64_t in; mach_msg_type_number_t c = VM_REGION_SUBMAP_INFO_COUNT_64;
        if (vm_region_recurse_64(mach_task_self(), &a, &sz, &depth, (vm_region_recurse_info_t)&in, &c) != KERN_SUCCESS || a >= gSwBase + gSwMapped) break;
        r += in.pages_resident; d += in.pages_dirtied;
        a += sz;
    }
    *res = (double)r * (double)vm_kernel_page_size / 1048576.0; *dirty = (double)d * (double)vm_kernel_page_size / 1048576.0;
}
static bool SwapInit(NSString *dir)
{
    const char *path = [dir stringByAppendingPathComponent:@"ror2ram.bin"].fileSystemRepresentation;
    unlink(path);
    gSwFd = open(path, O_RDWR | O_CREAT | O_TRUNC, 0600);
    if (gSwFd < 0) { fprintf(stderr, "[R2] file tam: khong tao duoc (loi %d), dung bo nho thuong\n", errno); return false; }
    fcntl(gSwFd, F_SETPROTECTIONCLASS, 4); // đọc/ghi được cả khi khóa máy
    unlink(path);                          // app thoát là iOS tự xóa, kể cả khi văng
    for (size_t want = kSwMax; want >= (512u << 20) && !gSwCap; want -= 256u << 20) {
        void *p = mmap(NULL, want + kSwPage, PROT_NONE, MAP_ANON | MAP_PRIVATE | MAP_NORESERVE, -1, 0);
        if (p == MAP_FAILED) continue;
        gSwBase = ((uintptr_t)p + kSwPage - 1) & ~(uintptr_t)(kSwPage - 1);
        gSwCap = want;
    }
    os_unfair_lock_lock(&gSwPageLock);
    bool ok = gSwCap && SwGrow(kSwSeg);
    os_unfair_lock_unlock(&gSwPageLock);
    if (!ok) { fprintf(stderr, "[R2] file tam: may khong du cho trong (loi %d), dung bo nho thuong\n", errno); return false; }
    // Tự đo ngay trên máy này: ghi 32 MB rồi xem iOS có tính vào RAM của app không.
    double before = SwFootprint();
    memset((void *)gSwBase, 0xA5, 32u << 20);
    double add = SwFootprint() - before;
    fprintf(stderr, "[R2] file tam: ghi thu 32 MB, RAM bi tinh them %.1f MB, toi da %zu MB\n", add, gSwCap >> 20);
    if (add > 8) { fprintf(stderr, "[R2] file tam: van bi tinh vao RAM, khong dung\n"); return false; }
    gSwIntro = (malloc_introspection_t){ .enumerator = zi_enum, .good_size = zi_good, .check = zi_check, .print = zi_print, .log = zi_log,
        .force_lock = zi_lock, .force_unlock = zi_lock, .statistics = zi_stat, .zone_locked = zi_locked };
    gSwZone = (malloc_zone_t){ .size = zs_size, .malloc = zs_malloc, .calloc = zs_calloc, .valloc = zs_valloc, .free = zs_free,
        .realloc = zs_realloc, .destroy = zs_destroy, .zone_name = "RoR2Swap", .introspect = &gSwIntro, .version = 4 };
    malloc_zone_register(&gSwZone);
    return true;
}

// ---------- Khi nào dùng file tạm ----------
// DOS2 đo được: dữ liệu hay dùng mà nằm trong file thì bị đẩy ra rồi đọc lại, gây khựng. Nên dùng RAM thật trước:
//  - Đang nạp nội dung lúc mở game, hoặc luồng nạp của Unity ("Loading.*"): sang file khi RAM còn dưới kSwHighMB. Phần này đa số ít dùng,
//    và để lại chừng đó RAM cho màn chơi.
//  - Mọi chỗ khác: chỉ khi RAM còn dưới kSwLowMB, để khỏi bị iOS tắt.
#define kSwHighMB 900
#define kSwLowMB 350
static int gSwPhase = 1;                       // 1: đang nạp nội dung lúc mở game, 0: xong
static long gSwAvail = 1 << 20;                // MB còn dùng được, đo lại sau mỗi 8 MB Unity xin và mỗi lần đo định kỳ
static uint64_t gSwAsked = 0, gSwCalls = 0, gSwMoved = 0;
#ifndef R2_AVAILABLE_MB
#define R2_AVAILABLE_MB() ((long)(os_proc_available_memory() >> 20))
#endif
static void R2SwapMeasure(void) { __atomic_store_n(&gSwAvail, R2_AVAILABLE_MB(), __ATOMIC_RELAXED); }

static bool R2OnLoader(void)
{
    static __thread int8_t kind;               // 0: chưa biết, 1: luồng nạp, 2: luồng khác
    if (!kind) {
        char name[64] = "";
        pthread_getname_np(pthread_self(), name, sizeof name);
        if (!name[0]) return false;            // chưa đặt tên: hỏi lại lần sau
        kind = strncmp(name, "Loading.", 8) == 0 ? 1 : 2;
    }
    return kind == 1;
}
static inline bool R2SwapWants(size_t n)
{
    if (!gSwapOn) return false;
    __atomic_add_fetch(&gSwCalls, 1, __ATOMIC_RELAXED);
    uint64_t t = __atomic_add_fetch(&gSwAsked, n, __ATOMIC_RELAXED);
    if ((t >> 23) != ((t - n) >> 23)) R2SwapMeasure();
    long mb = __atomic_load_n(&gSwAvail, __ATOMIC_RELAXED);
    if (mb >= kSwHighMB) return false;
    return mb < kSwLowMB || __atomic_load_n(&gSwPhase, __ATOMIC_RELAXED) || R2OnLoader();
}

// ---------- Unity gọi vào đây ----------
#define R2SW __attribute__((visibility("hidden"), used))
R2SW void *r2sw_malloc(size_t n)
{
    if (R2SwapWants(n)) {
        void *p = SwapAlloc(n);
        if (p) { __atomic_add_fetch(&gSwMoved, n, __ATOMIC_RELAXED); return p; }
    }
    return malloc(n);
}
R2SW void r2sw_free(void *p) { if (SwapOwns(p)) SwapFree(p); else free(p); }
R2SW void *r2sw_realloc(void *p, size_t n)
{
    if (!p) return r2sw_malloc(n);
    return SwapOwns(p) ? SwapRealloc(p, n) : realloc(p, n);
}
R2SW size_t r2sw_malloc_size(const void *p) { return SwapOwns(p) ? SwapSize(p) : malloc_size(p); }

void r2_swap_report(const char *why)
{
    if (!gSwCap) return;
    const double MB = 1048576.0;
    double res = 0, dirty = 0;
    SwapResident(&res, &dirty);
    task_events_info_data_t ev; mach_msg_type_number_t c = TASK_EVENTS_INFO_COUNT;
    memset(&ev, 0, sizeof ev);
    task_info(mach_task_self(), TASK_EVENTS_INFO, (task_info_t)&ev, &c);
    fprintf(stderr, "[R2] file tam (%s): dung %.0f MB, da mo %.0f, dang trong RAM %.0f, chua ghi %.0f%s; Unity xin %.0f MB / %llu lan, sang file %.0f MB; "
            "trang doc lai %d\n", why, gSwLive / MB, gSwMapped / MB, res, dirty, gSwFull ? ", HET CHO" : "",
            gSwAsked / MB, (unsigned long long)gSwCalls, gSwMoved / MB, ev.pageins);
}

// ---------- RoR2IOSPlugins.m gọi ----------
void r2_swap_start(void) { R2SwapMeasure(); gSwapOn = SwapInit(NSTemporaryDirectory()); }
void r2_swap_available(long mb) { __atomic_store_n(&gSwAvail, mb, __ATOMIC_RELAXED); }
void r2_swap_set_phase(int phase) { __atomic_store_n(&gSwPhase, phase, __ATOMIC_RELAXED); }
