# STEELBOND – Liên Kết Thép

Game đấu robot 3D phát triển trên **Unity 6 (`6000.6.7f1`, URP 3D)**, lấy cảm hứng từ không khí các bộ phim robot đấm bốc (*Real Steel*) với thiết kế và tên nhân vật hoàn toàn nguyên bản.

## Điểm nổi bật trong bản Vertical Slice hiện tại
- **2 mẫu Robot 3 lớp siêu chi tiết (~65k–71k tam giác/mẫu)** gồm *Khung xương (Endoskeleton)* → *Bộ phận chức năng (14 pít-tông thủy lực co giãn thực, turbine lõi xoay)* → *Vỏ giáp ngoài bung rời vật lý*:
  - **`IRONCLAD MK-IV` ("Rèn Thép")**: Phong cách võ sĩ bãi phế liệu linh hoạt — mũ đấm bốc đồng phay, mặt nạ lưới thép đục lỗ + mắt LED xanh, giáp ngực bạc xếp lớp ngang.
  - **`OBSIDIAN REX` ("Hắc Vương")**: Phong cách nhà vô địch hạng nặng — mũ vòm đen khí động học, giáp vai vòm carbon đen bóng-nhám, cẳng tay pít-tông trụ xoay 6 thanh đẩy.
- **Hư hỏng theo 5 bộ phận (Không có thanh máu chung):** Đầu, Lõi/Thân, Tay Trái, Tay Phải, Chân — giảm trần hồi phục tối đa qua các hiệp (tham khảo EA UFC 5), giáp bung rời vật lý lộ khung xương, đủ 4+1 điều kiện dừng trận (`CoreOverheatKO`, `HeadOverloadKO`, `LegFailureTenCount`, `TechnicalInspectionTKO`, `DecisionPoints`).
- **Điều khiển Giọng Nói Offline 2 động cơ (`Voice Studio` 4 Tab — 24 lệnh):**
  - Động cơ 1: **16-Band Log-Mel + DTW** (ghi mẫu giọng trực tiếp, hỗ trợ **100% Tiếng Việt** không phụ thuộc gói Speech Windows, lưu tự động ra JSON).
  - Động cơ 2: **Windows Offline `KeywordRecognizer`** chạy song song.
  - Chia 4 tab: **Đòn Đấm (7)** · **Đòn Đá (4)** · **Di Chuyển & Phòng Thủ (8)** · **Combo Chiến Thuật (5 ô ghép 3 bước)** — kèm nút **`▶ Xem chiêu`** biểu diễn trực tiếp trên robot 3D ngay trong Hangar.
- **Sửa chữa giữa hiệp 60 giây (3 bước):** Chẩn đoán → 4 Minigame theo loại lỗi (*Hàn giáp, Cân áp thủy lực, Xả nhiệt lõi, Thay nóng khớp*) → Hiệu chỉnh.
- **Đứng dậy sau Knockdown + Slow-Mo Replay `0.28x`:** 3 tư thế theo bộ phận còn tốt (*Chống tay / Lăn đứng / Đẩy chân*), nhấn nhịp khởi động lại tối đa 3 lần/trận, kết hợp chỉ số **Liên Kết HLV–Robot**.
- **5 góc Camera 3D & Bẫy Võ Đài:** Buồng lái (`1`, kính visor rạn nứt theo hư hại đầu), Góc 3 (`2`), Trên đầu (`3`), TV Broadcast (`4`), Hangar Soi Robot / So Sánh 2 Mẫu (`5`), cùng 3 điều kiện sàn **Khô / Dầu Trơn / Mưa Đêm**.

## Hướng dẫn mở & chạy thử
1. Cài **Unity Hub** và **Unity `6000.6.7f1`** (URP 3D).
2. Mở thư mục gốc của repository này trong Unity Hub.
3. Mở scene `Assets/Steelbond/Scenes/SteelbondArena.unity` và bấm **Play ▶**.

## Điều khiển nhanh
- **Di chuyển:** `WASD` / Cần trái tay cầm
- **Đòn Đấm:** `J` / Chuột trái (Jab) · `K` / Chuột phải (Cross) · `U / Q` (Hook Trái) · `I / E` (Hook Phải) · `O / F` (Uppercut) · `L / R` (Body Rip) · `Space` (Overdrive)
- **Đòn Đá:** `M` (Đá Quét Trụ) · `N` (Đạp Thẳng Bụng) · `B` (Đá Vòng Cầu) · `C` (Lên Gối)
- **Phòng thủ & Né:** Giữ `Left Shift` (Thủ Cao) · Giữ `Left Ctrl` (Thủ Thấp) · `Z / X` (Né Trái / Phải)
- **Giọng nói & Test nhanh:** `[V]` Bật/Tắt Micro · `6`–`0` Kích hoạt 5 Combo · `1`–`5` Đổi Camera · `[F6]` Test Sửa 60s · `[F7]` AI / Hình Nộm · `[F8]` Test Knockdown · `[Tab]` Về Hangar

## Tài liệu thiết kế
- [Kế hoạch Thiết kế & Phát triển Tổng thể (Tiếng Việt)](Docs/STEELBOND_Master_Plan.md)
- [Bản vẽ Kỹ thuật 2 Mẫu Robot (Robot Design Bible)](Docs/ROBOT_DESIGN_BIBLE.md)
