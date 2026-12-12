"""Biên dịch kiểm tra mã Metal. check_metal.py <thư mục> <shard> <số shard> <file kết quả>
Log mở chỉ in số đếm; chi tiết lỗi chỉ ghi vào file kết quả (gửi về repo private)."""
import collections, concurrent.futures as cf, glob, os, re, subprocess, sys
src, shard, n, out = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4]
files = sorted(glob.glob(os.path.join(src, "*.metal")))[shard::n]
metal = subprocess.check_output(["xcrun", "-sdk", "iphoneos", "-f", "metal"], text=True).strip()
sdk = subprocess.check_output(["xcrun", "-sdk", "iphoneos", "--show-sdk-path"], text=True).strip()
def run(f):
    try:
        p = subprocess.run([metal, "-c", "-w", "-std=ios-metal2.4", "-target", "air64-apple-ios15.0", "-isysroot", sdk, f, "-o", "/dev/null"],
                           capture_output=True, text=True, errors="replace", timeout=120)
        return f, p.returncode, p.stderr
    except subprocess.TimeoutExpired:
        return f, -1, "error: timeout"
bad, kinds = [], collections.Counter()
with cf.ThreadPoolExecutor(os.cpu_count()) as ex:
    for f, rc, err in ex.map(run, files):
        if rc:
            bad.append((os.path.basename(f), err))
            m = re.search(r"error: (.*)", err)
            kinds[re.sub(r"'[^']*'", "'?'", m.group(1)) if m else "khong ro"] += 1
with open(out, "w", encoding="utf-8") as o:
    o.write(f"shard {shard}/{n}: {len(files)} file, {len(bad)} loi\n")
    for k, v in kinds.most_common(): o.write(f"{v}\t{k}\n")
    for name, err in bad: o.write(f"\n=== {name}\n{err[:3000]}\n")
print(f"shard {shard}: {len(files)} file, {len(files) - len(bad)} dat, {len(bad)} loi")
