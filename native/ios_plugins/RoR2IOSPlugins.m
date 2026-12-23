// Plugin native của bản iOS RoR2. Chạy NGAY khi UnityFramework được nạp, trước main() và Unity:
//  1. Chuyển stdout/stderr (Unity và Debug.Log ghi ra đây) sang Documents/ror2_log.txt.
//     Không có Mac thì đây là cách duy nhất để đọc log từ iPhone. Lần chạy trước giữ ở ror2_log_truoc.txt.
//  2. Ghi máy, iOS, RAM, GPU có đọc texture BC không, và các thư mục dữ liệu quan trọng có mặt không.
//  3. Theo dõi RAM còn lại (0,25 giây một lần): hết RAM thì iOS đóng app mà không để lại dòng lỗi nào,
//     nên dòng "RAM con" cuối cùng là bằng chứng duy nhất.
// Lấy từ ValheimIOSPlugins.m (đã chạy trên iPhone 11 Pro Max), bỏ phần vá bundle và tay cầm.
// Không cài signal handler: IL2CPP dùng SIGSEGV để sinh NullReferenceException.
// Dòng log viết không dấu, để mở ở đâu cũng đọc được.
#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import <Metal/Metal.h>
#include <mach/mach.h>
#include <os/proc.h>
#include <stdio.h>
#include <string.h>
#include <sys/sysctl.h>
#include <unistd.h>

// RoR2Swap.m: bộ nhớ của Unity nằm trên file tạm khi RAM còn ít.
extern void r2_swap_start(void);
extern void r2_swap_available(long mb);
extern void r2_swap_set_phase(int phase);
extern void r2_swap_report(const char *why);

#define R2_EXPORT __attribute__((visibility("default"), used))

extern int64_t il2cpp_gc_get_used_size(void);
extern int64_t il2cpp_gc_get_heap_size(void);

static void r2_log_memory(const char *why)
{
    const double MB = 1048576.0;
    task_vm_info_data_t ti;
    mach_msg_type_number_t n = TASK_VM_INFO_COUNT;
    memset(&ti, 0, sizeof(ti));
    if (task_info(mach_task_self(), TASK_VM_INFO, (task_info_t)&ti, &n) == KERN_SUCCESS)
        fprintf(stderr, "[R2] RAM chi tiet (%s): tong %.0f MB, dinh %.0f, GPU %.0f, C# %.0f/%.0f\n", why,
                ti.phys_footprint / MB, ti.ledger_phys_footprint_peak / MB, ti.ledger_tag_graphics_footprint / MB,
                il2cpp_gc_get_used_size() / MB, il2cpp_gc_get_heap_size() / MB);
    r2_swap_report(why);
}

static void r2_start_monitor(void)
{
    static dispatch_source_t timer;
    static long last = -1, nextDetail = 1500;
    static int ticks = 0;
    timer = dispatch_source_create(DISPATCH_SOURCE_TYPE_TIMER, 0, 0, dispatch_get_global_queue(QOS_CLASS_UTILITY, 0));
    dispatch_source_set_timer(timer, dispatch_time(DISPATCH_TIME_NOW, 0), NSEC_PER_SEC / 4, NSEC_PER_SEC / 20);
    dispatch_source_set_event_handler(timer, ^{
        long mb = (long)(os_proc_available_memory() / 1048576);
        r2_swap_available(mb);
        if (last < 0 || labs(mb - last) >= 40) { last = mb; fprintf(stderr, "[R2] RAM con: %ld MB\n", mb); }
        if (mb < nextDetail) {
            while (mb < nextDetail && nextDetail > 0) nextDetail -= nextDetail > 800 ? 350 : 150;
            r2_log_memory("muc thap moi");
        } else if (++ticks % 240 == 0) {
            r2_log_memory("dinh ky");
        }
    });
    dispatch_resume(timer);
}

__attribute__((constructor)) static void r2_early_init(void)
{
    @autoreleasepool {
        NSFileManager *fm = NSFileManager.defaultManager;
        NSString *docs = NSSearchPathForDirectoriesInDomains(NSDocumentDirectory, NSUserDomainMask, YES).firstObject;
        if (docs == nil) return;
        [fm createDirectoryAtPath:docs withIntermediateDirectories:YES attributes:nil error:nil];

        NSString *logPath = [docs stringByAppendingPathComponent:@"ror2_log.txt"];
        NSString *oldPath = [docs stringByAppendingPathComponent:@"ror2_log_truoc.txt"];
        [fm removeItemAtPath:oldPath error:nil];
        [fm moveItemAtPath:logPath toPath:oldPath error:nil];
        if (freopen(logPath.fileSystemRepresentation, "w", stdout) != NULL) {
            setvbuf(stdout, NULL, _IONBF, 0); // không đệm: crash vẫn giữ được dòng cuối
            dup2(fileno(stdout), fileno(stderr));
            setvbuf(stderr, NULL, _IONBF, 0);
        }

        char model[64] = {0};
        size_t len = sizeof(model);
        sysctlbyname("hw.machine", model, &len, NULL, 0);
        NSProcessInfo *pi = NSProcessInfo.processInfo;
        NSString *ver = NSBundle.mainBundle.infoDictionary[@"CFBundleShortVersionString"];
        fprintf(stderr, "[R2] === RoR2 iOS khoi dong %s, ban %s ===\n", NSDate.date.description.UTF8String, ver.UTF8String ?: "?");
        fprintf(stderr, "[R2] May: %s, iOS %s\n", model, pi.operatingSystemVersionString.UTF8String);
        fprintf(stderr, "[R2] RAM may: %llu MB, RAM app con dung duoc: %zu MB\n",
                pi.physicalMemory / 1048576ULL, os_proc_available_memory() / 1048576);
        id<MTLDevice> dev = MTLCreateSystemDefaultDevice();
        int bc = -1; // -1: iOS cũ, không hỏi được
        if (@available(iOS 16.4, *)) bc = dev.supportsBCTextureCompression ? 1 : 0;
        fprintf(stderr, "[R2] GPU: %s, ho tro texture BC: %d\n", dev.name.UTF8String, bc);

        NSString *data = [NSBundle.mainBundle.bundlePath stringByAppendingPathComponent:@"Data"];
        for (NSString *p in @[ @"globalgamemanagers", @"level0", @"resources.assets", @"Raw/aa/catalog.json" ])
            fprintf(stderr, "[R2] Data/%s: %s\n", p.UTF8String,
                    [fm fileExistsAtPath:[data stringByAppendingPathComponent:p]] ? "CO" : "KHONG");
        fprintf(stderr, "[R2] Documents: %s\n", docs.UTF8String);
        // Bundle (2,6 GB) nằm trong Documents nhưng chép lại được từ PC: không để iCloud/Finder sao lưu. Hồ sơ người chơi vẫn được sao lưu.
        for (NSString *n in [fm contentsOfDirectoryAtPath:docs error:nil]) {
            if (![n hasPrefix:@"RoR2Bundles"]) continue;
            NSError *e = nil;
            BOOL ok = [[NSURL fileURLWithPath:[docs stringByAppendingPathComponent:n]] setResourceValue:@YES forKey:NSURLIsExcludedFromBackupKey error:&e];
            fprintf(stderr, "[R2] khong sao luu %s: %s\n", n.UTF8String, ok ? "OK" : e.description.UTF8String);
        }
        // Bộ nhớ có file phía sau. Đặt file "tat_file_tam.txt" vào Documents để tắt.
        if ([fm fileExistsAtPath:[docs stringByAppendingPathComponent:@"tat_file_tam.txt"]]) fprintf(stderr, "[R2] file tam: TAT theo tat_file_tam.txt\n");
        else r2_swap_start();
        r2_start_monitor();
    }
}

// C# gọi: 1 = đang nạp nội dung lúc mở game, 0 = xong (xem R2SwapWants trong RoR2Swap.m).
R2_EXPORT void r2_swap_phase(int phase) { r2_swap_set_phase(phase); r2_log_memory(phase ? "nap noi dung" : "nap xong"); }
R2_EXPORT int64_t r2_available_memory(void) { return (int64_t)os_proc_available_memory(); }
