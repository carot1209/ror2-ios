# ror2-ios

Công cụ chuyển bản game đã cài của chính bạn sang định dạng iOS, dùng cá nhân.
Repo này chỉ có mã tự viết và workflow. Không chứa và không cung cấp file, mã hay shader của game.

- `tools/BundleConv`: đổi nền tảng đích và texture của AssetBundle.
- `tools/RdefBuild`: dựng lại chunk RDEF cho DXBC từ metadata của Unity.
- `tools/hlslcc_cli`: dịch DXBC sang Metal, cần [HLSLcc](https://github.com/Unity-Technologies/HLSLcc).
- `tools/ShaderGraft`: ghép mã Metal vào bundle iOS, tính lại offset theo quy tắc Metal.
- `tools/check_metal.py`: biên dịch kiểm tra mã Metal trên macOS.

Quy tắc của workflow: chỉ chạy tay, không artifact, không cache, không in mã ra log. Kết quả gửi về repo private.
