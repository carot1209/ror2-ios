// Chạy trên macOS arm64 (GitHub Actions): bộ cấp phát file tạm của RoR2Swap.m. Quan trọng nhất: RAM bị tính có tăng không, dữ liệu có sai không.
// RAM còn lại được giả lập bằng gMB (trên macOS không có os_proc_available_memory).
static long gMB = 100;
#define R2_AVAILABLE_MB() gMB
#pragma clang diagnostic ignored "-Wunused-function"
#include "../ios_plugins/RoR2Swap.m"
#include <dlfcn.h>
#include <time.h>

static int gBad = 0;
#define CHECK(c, ...) do { bool ok_ = (c); printf("%s ", ok_ ? "DAT " : "HONG"); printf(__VA_ARGS__); puts(""); fflush(stdout); if (!ok_) gBad++; } while (0)
static double Now(void) { return clock_gettime_nsec_np(CLOCK_UPTIME_RAW) / 1e9; }
static size_t PickSize(unsigned r) {
    unsigned k = r >> 28;
    return k < 11 ? 1 + (r >> 6) % 700 : k < 14 ? 700 + (r >> 6) % 32000 : k < 15 ? 32000 + (r >> 6) % 3000 : 66000 + (r >> 6) % 400000;
}
enum { SLOTS = 6000, TH = 6 };
static struct { os_unfair_lock l; uint8_t *p; size_t n; uint8_t tag; } gS[SLOTS];
static int gWrong = 0;
static void Wrong(void) { __atomic_add_fetch(&gWrong, 1, __ATOMIC_RELAXED); }
static void Verify(uint8_t *p, size_t n, uint8_t t) {
    size_t step = n > 4096 ? 509 : 1;
    for (size_t i = 0; i < n; i += step) if (p[i] != t) { Wrong(); return; }
    if (p[n - 1] != t) Wrong();
}
static void *Worker(void *arg) {                       // các luồng trả khối của nhau, RAM còn lại đổi liên tục nên hai loại con trỏ trộn lẫn
    unsigned r = (unsigned)(uintptr_t)arg * 7919 + 1;
    for (int it = 0; it < 250000; it++) {
        r = r * 1664525u + 1013904223u; int i = (int)((r >> 7) % SLOTS);
        r = r * 1664525u + 1013904223u;
        if ((it & 1023) == 0) __atomic_store_n(&gSwAvail, (r >> 20 & 1) ? 100 : 2000, __ATOMIC_RELAXED);
        os_unfair_lock_lock(&gS[i].l);
        if (gS[i].p) {
            Verify(gS[i].p, gS[i].n, gS[i].tag);
            if ((r >> 12 & 7) == 0) {
                size_t n = PickSize(r * 31u); uint8_t *q = r2sw_realloc(gS[i].p, n);
                Verify(q, n < gS[i].n ? n : gS[i].n, gS[i].tag);
                memset(q, gS[i].tag, n); gS[i].p = q; gS[i].n = n;
            } else { r2sw_free(gS[i].p); gS[i].p = NULL; }
        } else {
            size_t n = PickSize(r); uint8_t *p = r2sw_malloc(n);
            if (!p || ((uintptr_t)p & 15) || r2sw_malloc_size(p) < n) Wrong();
            if (p) { gS[i].tag = (uint8_t)(r >> 9); gS[i].p = p; gS[i].n = n; memset(p, gS[i].tag, n); }
        }
        os_unfair_lock_unlock(&gS[i].l);
    }
    return NULL;
}
static double Speed(void *(*al)(size_t), void (*fr)(void *)) {
    enum { K = 512 }; void *a[K] = {0};
    double t = Now();
    for (int i = 0; i < 3000000; i++) { int k = (i * 7) & (K - 1); fr(a[k]); a[k] = al(32 + (size_t)(i * 13 & 511)); }
    t = Now() - t;
    for (int k = 0; k < K; k++) fr(a[k]);
    return t * 1e9 / 3000000;
}
__attribute__((noinline)) static void *Plain(size_t n) { void *volatile p = malloc(n); return p; }
static bool Moved(size_t n) { void *p = r2sw_malloc(n); bool m = SwapOwns(p); r2sw_free(p); return m; }
static void *NamedThread(void *name) { pthread_setname_np(name); return (void *)(uintptr_t)Moved(100); }
static bool MovedOn(const char *name) { pthread_t t; void *r; pthread_create(&t, NULL, NamedThread, (void *)name); pthread_join(t, &r); return r != NULL; }

int main(void)
{
    int badc = 0;
    for (size_t n = 1; n <= kSwSmall; n++) {
        uint32_t c = SwClass(n);
        if (c >= kSwClasses || SwClassSize(c) < n || (c && SwClassSize(c - 1) >= n) || SwClassSize(c) % 16) badc++;
    }
    CHECK(!badc, "bang 40 co: %d sai", badc);
    void *early = r2sw_malloc(1000);                   // Unity cấp trước khi file tạm được mở
    CHECK(early && !SwapOwns(early), "truoc khi mo: malloc thuong");
    r2_swap_start();
    CHECK(gSwapOn, "mo duoc file tam");
    if (!gSwapOn) { puts("CO LOI"); return 1; }
    r2sw_free(early);

    // ---- Khi nào dùng ----
    pthread_setname_np("UnityMain");
    long lv[] = { 2000, 600, 200 }; int got[3][3];
    for (int i = 0; i < 3; i++) {
        gMB = lv[i]; R2SwapMeasure();
        r2_swap_set_phase(1); got[i][0] = Moved(100);
        r2_swap_set_phase(0); got[i][1] = Moved(100); got[i][2] = MovedOn("Loading.PreloadManager");
    }
    CHECK(!got[0][0] && !got[0][1] && !got[0][2], "con 2000 MB: chi dung RAM");
    CHECK(got[1][0] && !got[1][1] && got[1][2], "con 600 MB: chi luc nap noi dung va luong nap");
    CHECK(got[2][0] && got[2][1] && got[2][2] && MovedOn("Khac"), "con 200 MB: tat ca");
    gMB = 2000; R2SwapMeasure(); gMB = 100;
    for (int i = 0; i < 3; i++) r2sw_free(r2sw_malloc(4 << 20));
    CHECK(gSwAvail == 100, "tu do lai RAM sau moi 8 MB");

    // ---- RAM bị tính ----
    double f0 = SwFootprint();
    uint8_t *big = Plain(300 << 20); memset(big, 7, 300 << 20);
    double f1 = SwFootprint();
    free(big);
    double f2 = SwFootprint();
    enum { Q = 4800 }; static uint8_t *q[Q];
    for (int i = 0; i < Q; i++) { q[i] = r2sw_malloc(65536); memset(q[i], i & 255, 65536); } // 300 MB
    double f3 = SwFootprint(), rs, dt; SwapResident(&rs, &dt);
    CHECK(f1 - f0 > 280, "malloc 300 MB: RAM bi tinh them %.0f MB", f1 - f0);
    CHECK(f3 - f2 < 12, "file tam 300 MB: RAM bi tinh them %.1f MB (dang trong RAM %.0f, chua ghi %.0f)", f3 - f2, rs, dt);
    CHECK(rs > 250, "co cham that vao 300 MB");
    int ms = msync((void *)gSwBase, gSwMapped, MS_SYNC | MS_INVALIDATE);
    SwapResident(&rs, &dt);
    int bad = 0; double t0 = Now();
    for (int i = 0; i < Q; i++) for (int k = 0; k < 65536; k += 4093) if (q[i][k] != (i & 255)) { bad++; break; }
    CHECK(ms == 0 && !bad, "day ra file (con trong RAM %.0f MB) roi doc lai: %d khoi sai, %.0f ms", rs, bad, (Now() - t0) * 1e3);
    r2_swap_report("thu");
    for (int i = 0; i < Q; i++) r2sw_free(q[i]);
    CHECK(gSwLive == 0, "tra het: con %lld byte", gSwLive);

    // ---- Nơi khác gọi thẳng hàm hệ thống trên con trỏ của ta ----
    void (*sfree)(void *) = dlsym(RTLD_DEFAULT, "free"); void *(*sre)(void *, size_t) = dlsym(RTLD_DEFAULT, "realloc");
    size_t (*sms)(const void *) = dlsym(RTLD_DEFAULT, "malloc_size");
    char *a = r2sw_malloc(100); strcpy(a, "xin chao");
    CHECK(SwapOwns(a) && sms(a) >= 100, "he thong nhan ra con tro: %zu", sms(a));
    a = sre(a, 5000);
    CHECK(a && !strcmp(a, "xin chao"), "he thong realloc duoc");
    sfree(a);
    CHECK(gSwLive == 0, "he thong free duoc: con %lld byte", gSwLive);

    // ---- Nhiều luồng ----
    double t1 = Now(); pthread_t t[TH];
    for (long i = 0; i < TH; i++) pthread_create(&t[i], NULL, Worker, (void *)(i + 1));
    for (int i = 0; i < TH; i++) pthread_join(t[i], NULL);
    int inFile = 0, inRam = 0; for (int i = 0; i < SLOTS; i++) if (gS[i].p) { if (SwapOwns(gS[i].p)) inFile++; else inRam++; }
    CHECK(!gWrong && inFile > 500 && inRam > 500, "6 luong, 1,5 trieu luot: %d loi (%d khoi trong file, %d trong RAM), %.1f giay", gWrong, inFile, inRam, Now() - t1);
    for (int i = 0; i < SLOTS; i++) if (gS[i].p) r2sw_free(gS[i].p);
    int busy = 0; for (uint32_t i = 0; i < kSwPages; i++) busy += gSwState[i] != SW_FREE;
    CHECK(gSwLive == 0 && busy <= kSwClasses, "tra het: con %lld byte, giu lai %d trang", gSwLive, busy);

    // ---- Tốc độ ----
    double pl = Speed(Plain, free);
    gMB = 5000; R2SwapMeasure(); double off = Speed(r2sw_malloc, r2sw_free);
    gMB = 100; R2SwapMeasure(); double on = Speed(r2sw_malloc, r2sw_free);
    printf("cap+tra: malloc goc %.0f ns, qua r2sw dung RAM %.0f ns, dung file %.0f ns\n", pl, off, on);
    CHECK(off < pl + 60 && on < pl + 150, "khong cham hon nhieu");

    // ---- Hết chỗ thì quay về malloc thường ----
    int n = 0; static void *g[400];
    while (n < 400) { g[n] = r2sw_malloc(7 << 20); if (!SwapOwns(g[n++])) break; }
    CHECK(n > 150 && n < 400 && g[n - 1], "het file tam sau %d x 7 MB thi dung malloc thuong", n - 1);
    for (int i = 0; i < n; i++) r2sw_free(g[i]);
    CHECK(gSwLive == 0, "tra het");
    printf("%s\n", gBad ? "CO LOI" : "TAT CA DAT");
    return gBad != 0;
}
