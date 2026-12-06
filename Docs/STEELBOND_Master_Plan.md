# STEELBOND – LIÊN KẾT THÉP
## TÀI LIỆU THIẾT KẾ TỔNG THỂ & KIẾN TRÚC KỸ THUẬT (MASTER DESIGN & TECHNICAL PLAN)

> **Phiên bản:** 1.0 (Production Baseline — Đồng bộ trực tiếp với Vertical Slice Unity 6 `6000.6.7f1`)  
> **Thể loại:** 3D Robot Boxing / Cơ khí Chiến thuật (3D Mechanical Combat & Coach Simulation)  
> **Sở hữu trí tuệ (IP):** 100% nguyên bản (Original IP — cốt truyện, tạo hình khung xương, thương hiệu giải đấu, âm thanh độc lập)  
> **Mục tiêu phần cứng phát triển & vận hành:** PC Windows — NVIDIA RTX 5050 (8 GB VRAM), 16 GB RAM  
> **Hồ sơ nhà phát triển mục tiêu:** Solo Developer khởi đầu từ nền tảng lập trình Web (Java / JavaScript)

---

## MỤC LỤC
1. [Phân tích Chiến lược & Tổng quan Dự án (Executive Analysis)](#1-phân-tích-chiến-lược--tổng-quan-dự-án-executive-analysis)
2. [Đánh giá & Lựa chọn Game Engine (Unity 6 URP vs UE5 vs Godot 4)](#2-đánh-giá--lựa-chọn-game-engine-unity-6-urp-vs-ue5-vs-godot-4)
3. [Thiết kế Chuyên sâu & Công thức Định lượng cho 7 Cơ chế Cốt lõi](#3-thiết-kế-chuyên-sâu--công-thức-định-lượng-cho-7-cơ-chế-cốt-lõi)
4. [Kiến trúc Kỹ thuật Unity 6 & Ngân sách Hiệu năng RTX 5050](#4-kiến-trúc-kỹ-thuật-unity-6--ngân-sách-hiệu-năng-rtx-5050)
5. [Lộ trình Phát triển Thực tế cho Solo Beginner (Phased Roadmap)](#5-lộ-trình-phát-triển-thực-tế-cho-solo-beginner-phased-roadmap)

---

## 1. PHÂN TÍCH CHIẾN LƯỢC & TỔNG QUAN DỰ ÁN (EXECUTIVE ANALYSIS)

### 1.1. Ảo vọng Cốt lõi (Core Fantasy)
Trong phần lớn game đối kháng thông thường, người chơi chỉ là "bộ điều khiển cú đấm" nhìn vào hai thanh máu dài ở mép trên màn hình. **STEELBOND – Liên Kết Thép** đảo ngược hoàn toàn trải nghiệm đó:

> **Bạn là Huấn Luyện Viên (HLV) kiêm Kỹ Sư Cơ Khí ở góc võ đài.**  
> Bạn dựng nên chiến binh thép từ một bộ khung xương titan cũ kỹ; tự tay siết từng con bu-lông giáp, chọn linh kiện đánh đổi giữa sức mạnh và tốc độ; bước vào võ đài đầy khói dầu và tia lửa; đọc từng vết nứt trên tay, chân, lõi phản ứng của đối thủ để ra đòn phá hủy cơ cấu; chạy đua với đồng hồ **60 giây giữa hiệp** để hàn giáp, xả nhiệt lõi hay thay nóng khớp tay; hô vang **khẩu lệnh chiến thuật** xuyên qua tiếng gầm kim loại; và nuôi dưỡng mối **Liên Kết (Steelbond)** sống còn cùng cỗ máy duy nhất đã đi cùng bạn từ sân đấu bãi phế liệu đến đỉnh cao Giải Đấu Chính Thức.

### 1.2. Điểm Bán Hàng Độc Nhất (Unique Selling Propositions — USP)
Sự khác biệt tạo nên sức hút thị trường của STEELBOND nằm ở giao điểm của **3 trụ cột hiếm có**:
1. **Hư hại Cơ khí Theo Bộ phận — Không Thanh Máu Chung (Diegetic Limb-Based Destruction):** Sát thương không chỉ là con số trừ đi mà *trực tiếp biến dạng cơ thể robot* (rụng giáp ngoài, lộ khung xương titan, tóe tia lửa, rò dầu thủy lực, nứt kính buồng lái góc nhìn thứ nhất) và *tước bỏ năng lực thực chiến* tương ứng (mất tay mất lực đấm, sụp chân mất trụ, quá nhiệt lõi gây KO). Kết hợp trần hồi phục suy giảm theo từng hiệp (lấy cảm hứng tinh thần từ EA UFC 5).
2. **Kỹ thuật 60 Giây Giữa Hiệp (Active Skill-Based Pit-Stop):** Thay vì ngồi xem đoạn cắt cảnh chờ hồi máu tự động, 60 giây giữa hai hiệp là một "trận chiến thứ hai" bằng trí óc và kỹ năng thao tác cơ khí — tạo lợi thế hoàn toàn bằng trình độ người chơi (**0% Pay-to-Win**).
3. **Chỉ đạo Bằng Giọng nói & Kinh tế Ngang Hàng (Voice Tactical Commands & Sidegrade Economy):** Lệnh thoại gọi chuỗi combo tự thiết lập cùng hệ thống linh kiện đánh đổi (Sidegrade), có hao mòn thực tế và hoàn toàn nói không với Gacha/Lootbox.

### 1.3. Phân tích Rủi ro Lớn nhất cho Solo Beginner & Chiến lược Giảm thiểu
Một ý tưởng giàu chiều sâu với 7 cơ chế lớn là con dao hai lưỡi với người lần đầu làm game. Dưới đây là **6 rủi ro chí mạng** và cách xử lý dứt điểm từ ngày đầu:

| Mức độ | Rủi ro (Risk) | Hậu quả nếu không kiểm soát | Chiến lược Giảm thiểu (Mitigation) |
| :--- | :--- | :--- | :--- |
| **Cực cao** | **Phình to quy mô (Scope Creep)** — làm cả 7 hệ thống + Online + Voice + Webcam cùng lúc | Mắc kẹt 6 tháng không có bản chơi được, mất động lực và bỏ dự án | Triển khai theo **Vertical Slice -> Offline MVP -> Career -> Online**. Tách bạch từng module qua Event Bus (`CombatEvents`) để từng tính năng chạy độc lập. |
| **Cao** | **Cảm giác đấm thiếu lực ("Floaty Boxing")** trong 3D | Đánh nhau trông như hai hình nộm chạm nhau nhẹ hều | Áp dụng bộ tứ *Game Feel*: **Swept SphereCast Hitbox** theo từng bộ phận + **Hitstop (45–85ms)** + **Camera Impulse Shake** + **Sparks/Metal Impact Layering**. |
| **Cao** | **Chi phí & độ phức tạp Animation + 3D Art** cho nhiều robot có 3 lớp cấu tạo | Không thể tự nặn tay hàng chục model 3D và trăm bộ animation mo-cap | Xây dựng **Khung xương chuẩn hóa 29 khớp (`RobotRigRefs`)** + **Procedural Combat Animation / IK Rigging** chia sẻ chung cho mọi robot; giai đoạn đầu tập trung làm thật xuất sắc 2 mẫu nguyên bản (`IroncladMkIV`, `ObsidianRex`). |
| **Trung bình** | **Độ trễ nhận diện giọng nói & môi trường ồn** | Hô chiêu nhưng 1 giây sau robot mới đấm hoặc nhận nhầm tiếng quạt | Chỉ dùng Voice cho **Macro Combo chiến thuật** (không dùng cho từng cú Jab đơn lẻ); xử lý **100% Offline** bằng Keyword Spotting gọn nhẹ (Windows Speech ở Phase 0 -> Sherpa-ONNX / MFCC-DTW ở Phase 1), luôn có phím tắt dự phòng `1–4`. |
| **Trung bình** | **Giới hạn phần cứng Dev (16 GB RAM / RTX 5050 8 GB VRAM)** | Tràn RAM khi biên dịch shader, giật Editor, chờ build lâu | Chọn **Unity 6 URP** thay vì UE5 Lumen/Nanite; giới hạn texture tối đa 2K cho nhân vật, tận dụng SRP Batcher và nén VRAM chuẩn BC7/DXT5. |
| **Trung bình** | **Gian lận, Lạm phát & RMT (Mua bán tiền thật) ở Online Economy** | Kinh tế sụp đổ ngay tuần đầu ra mắt | **Không làm Online trong 6 tháng đầu.** Khi mở Online: mọi kiểm tra chỉ số/giao dịch chạy phía Server (Server-Authoritative), khóa biên độ giá, đánh thuế sàn 8%, cooldown giao dịch 7 ngày, và cơ chế hao mòn linh kiện (*Wear*). |

---

## 2. ĐÁNH GIÁ & LỰA CHỌN GAME ENGINE (UNITY 6 URP VS UE5 VS GODOT 4)

Việc chọn Engine phải dựa trên **3 thực tế không thể thay đổi của bạn**: (1) Đã quen tư duy lập trình **Java / JavaScript**, (2) Chưa từng xuất bản game 3D trước đây, (3) Máy tính **RTX 5050 (8 GB VRAM) & 16 GB RAM**.

### 2.1. Bảng So sánh Chuyên sâu

| Tiêu chí Đánh giá | **Unity 6 (`6000.6.7f1`) + URP** | **Unreal Engine 5 (5.4+)** | **Godot 4 (4.3+ Forward+)** |
| :--- | :--- | :--- | :--- |
| **Ngôn ngữ & Mức độ thân thiện với dev Java/JS** | **C# (.NET)** — gần như "anh em sinh đôi" với Java (OOP, Interface, Generics, GC, `async/await`). Chuyển sang viết sạch ngay trong 3–5 ngày. | **C++** (con trỏ, quản lý bộ nhớ, hệ thống Macro `UCLASS`/`UPROPERTY`, compile chậm) hoặc **Blueprints** (rối mắt khi quản lý 7 hệ thống dữ liệu). | **GDScript** (giống Python, dễ) hoặc **C#** (nhưng plugin/tài liệu cộng đồng 3D đa phần viết bằng GDScript). |
| **Tải lên phần cứng (RTX 5050 8GB / 16GB RAM)** | **Rất tối ưu.** Editor chỉ chiếm ~2.5–4.5 GB RAM, biên dịch C# mất 2–5 giây. URP chạy mượt **90–144 FPS @ 1080p/1440p** với HDR, SSAO, Bloom, MSAA 4x. | **Rất nặng cho 16GB RAM.** Editor + Shader Compiler + Visual Studio dễ chạm ngưỡng 15–16 GB RAM gây tràn bộ nhớ (disk swap). Lumen/Nanite ép VRAM 8GB gần sát trần khi vừa chạy Editor vừa Play-In-Editor. | **Siêu nhẹ (~1 GB RAM)**, khởi động dưới 3 giây. Tuy nhiên hiệu năng đổ bóng nhiều đèn động & post-processing 3D phức tạp chưa ổn định bằng URP. |
| **Hệ sinh thái cho 7 Cơ chế của STEELBOND** | **Tuyệt đối vượt trội:** Có sẵn *Cinemachine* (cho 5 góc máy), *New Input System* (Gamepad/KB), *Animation Rigging* (IK đấm & Knockdown), *Windows Speech / Sherpa-ONNX / Unity Sentis* (Voice & MediaPipe Webcam), *Asset Store* khổng lồ cho SFX/VFX/Shader kim loại. | Rất mạnh về đồ họa siêu thực & Animation (Control Rig, Chaos Destruction), nhưng chi phí học tập quá lớn cho 1 người mới, tích hợp thư viện Voice/Webcam ngoài khó khăn hơn nhiều. | Hệ thống 3D IK, Camera Director tương đương Cinemachine, và hệ sinh thái plugin Voice/MediaPipe C# còn hạn chế — solo beginner sẽ tốn quá nhiều công tự viết công cụ nền. |
| **Đồ họa "Kim loại Công nghiệp" kiểu Real-Steel** | **Rất sắc nét khi cấu hình đúng URP:** ACES Filmic Tonemapping + SSAO + Bloom ngưỡng 0.95 + Metallic/Smoothness PBR chuẩn tạo độ bóng dầu, rỉ sét, tia lửa và ánh sáng rim-light cực kỳ điện ảnh. | Đẹp sẵn ở mức AAA out-of-the-box nhờ Lumen, nhưng cần máy 32GB RAM / 12–16GB VRAM để làm việc thoải mái. | Đạt mức khá tốt (khá hợp game Stylized/Indie), cần nhiều công tinh chỉnh shader để đạt độ "nặng" của kim loại ẩm ướt & ánh sáng sàn đấu. |
| **Khả năng mở rộng Multiplayer & Thương mại** | Netcode for GameObjects / Photon Fusion / FishNet chín muồi; dễ tìm tài liệu tiếng Việt & quốc tế. | Mạnh sẵn cho bắn súng/hành động mạng (Replication built-in), nhưng đòi hỏi kiến thức C++ sâu. | Multiplayer tích hợp gọn, nhưng ít giải pháp anti-cheat / backend thương mại sẵn cho kinh tế PvP quy mô lớn. |

### 2.2. Kết luận Kiến trúc
> **Lựa chọn tối ưu 100%: Unity 6 (`6000.6.7f1`) kết hợp Universal Render Pipeline (URP).**
> - Khai thác trực tiếp vốn kiến thức **Java/JS** của bạn sang **C#** mà không vướng rào cản C++.
> - Vừa khít hoàn hảo với sức mạnh **RTX 5050 (8GB VRAM) + 16GB RAM**, giữ tốc độ lặp (iteration loop: sửa code -> chạy thử) dưới 5 giây — yếu tố quyết định giúp người mới hoàn thành được game!
> - URP được cấu hình chuẩn công nghiệp (HDR + ACES + SSAO + 4 Shadow Cascades + MSAA 4x) đủ sức tạo ra bầu không khí võ đài thép lạnh, dầu loang và tia lửa điện không thua kém game AA/AAA.

---

## 3. THIẾT KẾ CHUYÊN SÂU & CÔNG THỨC ĐỊNH LƯỢNG CHO 7 CƠ CHẾ CỐT LÕI

Mọi cơ chế dưới đây đều được thiết kế kèm **công thức toán học định lượng** và ánh xạ trực tiếp 1-1 với các kiểu dữ liệu trong namespace `Steelbond.Core` của dự án Unity.

---

### 3.1. Cơ chế 1: Hư hại Theo Bộ phận & Trần Hồi phục Suy giảm (Limb-Based Damage & UFC-5 Degradation)

#### Cấu trúc dữ liệu cốt lõi
Không tồn tại biến `TotalHP`. Mỗi robot gồm **5 phân vùng độc lập** (`BodyPartId`):
1. `Head` (Đầu & Cảm biến quang học / Buồng lái)
2. `TorsoCore` (Thân trên & Lò phản ứng lõi)
3. `LeftArm` (Tay trái — thường là tay dẫn Jab / che chắn)
4. `RightArm` (Tay phải — thường là tay uy lực Cross / Hook / Uppercut)
5. `Legs` (Khung chậu & Hệ trụ chân thủy lực)

Mỗi bộ phận quản lý 4 thông số thực (`PartDurabilityState`):
- $D_t \in [0,\; M_t]$: **Độ bền hiện tại** (`CurrentDurability`, khởi đầu `100.0`).
- $M_t \in [M_{floor},\; 100]$: **Trần hồi phục tối đa** (`MaxHealCap`, khởi đầu `100.0`, sàn $M_{floor} = 25.0$).
- $H_t \in [0,\; 100]$: **Tải nhiệt / Quá áp cục bộ** (`ThermalLoad`, quyết định trực tiếp ở `TorsoCore` và độ sốc cảm biến ở `Head`).
- $A_t \in \{0, 1, 2\}$: **Cấp độ Giáp ngoài** (`Full` -> `Cracked/Partial` khi $D_t < 65\%$ -> `Exposed Endoskeleton` khi $D_t < 35\%$).

#### Công thức Tính Sát thương Hiệu dụng ($\Delta d$)
Khi một cú đánh loại `AttackType` có sát thương gốc $B_{dmg}$ đánh trúng bộ phận $p$:

$$\Delta d = B_{dmg} \cdot K_{vel} \cdot (1 - R_{guard}) \cdot M_{armor}(p) \cdot M_{counter} \cdot M_{hazard}$$

Trong đó:
- $K_{vel} \in [0.85, 1.25]$: Hệ số động năng (phụ thuộc độ khỏe cánh tay ra đòn và tốc độ bước tới).
- $R_{guard}$: Hệ số giảm sát thương khi đỡ đúng vùng (`HighGuard` chặn `Head`/`Arms`, `LowGuard` chặn `TorsoCore`/`Legs`):
  - Không đỡ (`None`): $R_{guard} = 0.0$
  - Đỡ đúng vùng (tay đỡ còn nguyên >40%): $R_{guard} = 0.70$ (giảm 70% sát thương, nhưng tay đỡ nhận lại `25%` lực phản chấn!)
  - Đỡ đúng vùng (tay đỡ đã hỏng <40%): $R_{guard} = 0.42$ (rất dễ bị phá thế thủ).
- $M_{armor}(p)$: Hệ số giáp ngoài: `0.80` khi giáp nguyên vẹn, `1.00` khi giáp nứt, **`1.35`** khi giáp đã bung lộ khung xương trần!
- $M_{counter}$: `1.30` nếu đánh phản công đúng lúc đối thủ đang vung tay (*Counter Window*).
- $M_{hazard}$: `1.25` sát thương điện giật bổ sung lên `Head`/`Arms` nếu đang ở chế độ sân `Rain` và bộ phận đã lộ khung xương.

#### Công thức Suy giảm Trần Hồi phục kiểu EA UFC 5 (Max-Heal Cap Degradation)
Mỗi khi bộ phận $p$ nhận sát thương thực $\Delta d > 0$:

$$D_{new} = \max(0,\; D_{old} - \Delta d)$$

$$M_{new} = \max\Big(25.0,\; M_{old} - \Delta d \cdot \big(\alpha_p + \beta_{exposed} \cdot \mathbb{I}_{exposed}\big)\Big)$$

Với bảng hệ số suy giảm vĩnh viễn $\alpha_p$:
- `Head`: $\alpha = 0.38$ (vi mạch & thấu kính khó phục hồi nhất)
- `Legs`: $\alpha = 0.34$ (biến dạng trục chịu lực)
- `TorsoCore`: $\alpha = 0.32$ (nứt buồng tản nhiệt)
- `LeftArm` / `RightArm`: $\alpha = 0.30$
- Phạt lộ khung xương: $\beta_{exposed} = 0.22$ khi $D_{old} < 35\%$ ($\mathbb{I}_{exposed} = 1$).

> **Ví dụ Định lượng Thực chiến (Minh họa qua 3 Hiệp):**  
> - **Hiệp 1:** Tay trái Ironclad nhận tổng $\Delta d = 40$ khi còn giáp ($\mathbb{I}_{exposed}=0$).  
>   $\rightarrow D = 60.0$; trần hồi phục tụt $M = 100 - (40 \times 0.30) = \mathbf{88.0}$.  
> - **Pit-Stop cuối Hiệp 1:** HLV thực hiện minigame Hàn giáp chuẩn 90% $\rightarrow$ phục hồi tay trái lên $D = 60 + (88 - 60) \times 0.90 = \mathbf{85.2}$ (không bao giờ về lại được 100% trừ khi Thay Nóng linh kiện!).  
> - **Hiệp 2:** Tay trái dính liên tiếp đòn nặng $\Delta d = 65$ (trong đó 20 sát thương diễn ra sau khi rụng giáp ở ngưỡng <35%).  
>   $\rightarrow$ Suy giảm trần $= (45 \times 0.30) + (20 \times 0.52) = 13.5 + 10.4 = 23.9 \rightarrow M = 88.0 - 23.9 = \mathbf{64.1}$, $D = 20.2$.  
> - **Hệ quả chiến thuật:** Càng kéo về hiệp 3, các vết thương tích lũy biến hai cỗ máy thành những chiến binh tàn phế đầy kịch tính — buộc HLV phải đổi lối đánh hoặc đánh cược 25 giây quý giá để Thay Nóng linh kiện!

#### Ma trận Hệ quả Hư hại lên Gameplay (Damage-to-Gameplay Penalty Matrix)

| Bộ phận (`BodyPartId`) | Nguyên vẹn (`70%–100%`) | Nứt giáp (`35%–69%`) | Lộ khung xương (`15%–34%`) | Báo động đỏ (`0%–14%`) |
| :--- | :--- | :--- | :--- | :--- |
| **`Head`** | HUD rõ nét, lệnh thoại trễ chuẩn (`220ms`) | Kính buồng lái nứt Cấp 1; lệnh thoại trễ `+100ms` | Kính nứt Cấp 2 + nhiễu sọc; khóa mục tiêu chậm `30%`; trễ lệnh thoại `+250ms` | Kính vỡ mảng Cấp 3; mỗi đòn vào đầu có 65% gây choáng ngắn; chạm `0%` $\rightarrow$ **`HeadOverloadKO`** |
| **`TorsoCore`** | Tản nhiệt chuẩn `8.0/s` | Tản nhiệt giảm `-25%`; khói nhẹ sau lưng | Tản nhiệt giảm `-55%`; mỗi đòn đánh sinh `+30%` nhiệt; tiếng còi báo áp suất | Quá nhiệt chạm `100%` duy trì `2.5s` hoặc Độ bền = `0%` $\rightarrow$ **`CoreOverheatKO`** |
| **`LeftArm` / `RightArm`** | 100% lực đánh & tốc độ | Lực đấm tay đó `-18%`; thời gian thu tay `+15%` | Lực đấm `-42%`; thu tay `+35%`; hiệu quả đỡ đòn giảm mạnh; rò dầu thủy lực | Mất quyền tung chiêu hạng nặng (`Hook`/`Uppercut`/`Overdrive`) bằng tay này; tay thõng rung nhẹ |
| **`Legs`** | 100% tốc độ di chuyển & Slip | Tốc độ `-15%`; thời gian hồi bước né `+20%` | Tốc độ `-40%`; bước trượt trên `OilSlick` dễ ngã chúi; khập khiễng rõ rệt | Tốc độ `-60%`; mất khả năng Dash; dính đòn nặng hoặc chạm `0%` $\rightarrow$ **Knockdown (`LegFailureTenCount`)** |

#### 4 + 1 Điều kiện Kết thúc Trận đấu (`FightStoppageReason`)
1. **`CoreOverheatKO`**: Lõi đạt `ThermalLoad >= 100%` liên tục `2.5 giây` hoặc `TorsoCore.CurrentDurability <= 0` $\rightarrow$ Lò phản ứng ngắt khẩn cấp (Thermal Shutdown), robot gục tại chỗ, KO lập tức.
2. **`HeadOverloadKO`**: `Head.CurrentDurability <= 0` hoặc nhận chuỗi sát thương choáng liên hoàn vượt ngưỡng `Shock >= 100%` $\rightarrow$ Mất kết nối tín hiệu HLV–Robot, KO lập tức.
3. **`LegFailureTenCount`**: Chân sụp trụ gây Knockdown (hoặc bị đánh gục) và không hoàn thành nhịp Reboot trước tiếng đếm `10` của trọng tài, HOẶC bị Knockdown lần thứ 4 trong cùng một trận (luật *3-Knockdown Rule*).
4. **`TechnicalInspectionTKO`**: Trọng tài kỹ thuật cho dừng trận giữa chừng khi $\ge 2$ bộ phận đồng thời tụt xuống dưới `10%` và xuất hiện rò rỉ cháy nổ lõi nguy hiểm (đặc biệt nghiêm ngặt tại Giải Đấu Chính Thức).
5. **`DecisionPoints`**: Hết tổng số hiệp (3 hiệp Underground / 5 hiệp Official) mà chưa có KO $\rightarrow$ 3 Giám khảo chấm điểm theo hệ thống 10-Point Must dựa trên: *(a) Tổng sát thương thực gây ra (45%)*, *(b) Số tấm giáp đánh bung & bộ phận đánh nát (35%)*, *(c) Số lần Knockdown & kiểm soát nhịp áp sát (20%)*.

---

### 3.2. Cơ chế 2: Sửa chữa Kỹ thuật 60 Giây Giữa Hiệp (Between-Round Pit-Stop Repair)

Mỗi khoảng nghỉ giữa hiệp kéo dài **đúng 60.0 giây** theo thời gian thực (`PitStopRepair` phase). HLV phải điều phối một quy trình 3 bước chặt chẽ — **mọi lợi thế đều đến từ phán đoán chiến thuật và độ khéo léo tay nghề**.

#### Quy trình 3 Bước & Phân bổ Thời gian

```mermaid
flowchart LR
    A["Bước 1: Chẩn đoán X-Ray (5-8s)"] --> B["Bước 2: Chọn Bộ phận & Minigame Lỗi (38-48s)"]
    B --> C{"Còn thời gian > 12s?"}
    C -- "Có (Sửa thêm bộ phận 2)" --> B
    C -- "Không (Chốt sửa)" --> D["Bước 3: Hiệu chuẩn Khớp (5-8s)"]
    D --> E["Ra sân Hiệp tiếp theo"]
```

1. **Bước 1 — Chẩn đoán (`Diagnose`, ~5–8 giây):**
   - Giao diện cắt lớp X-Ray quét toàn thân robot 3D. Hiển thị trực quan 5 bộ phận kèm chỉ số `Current / MaxHealCap`, thanh nhiệt lõi và **nhãn mã lỗi ưu tiên** (`RepairErrorType`).
   - Quyết định chiến lược của HLV: *Chấp nhận bỏ phế tay trái để cứu đôi chân?* Hay *Dồn 25 giây Thay Nóng tay phải để lật kèo hiệp cuối?*
2. **Bước 2 — Minigame Sửa chữa Đặc thù Theo Loại Lỗi (`Error-Type Repair Minigame`):**

| Mã lỗi (`RepairErrorType`) | Tình huống xuất hiện | Cơ chế Minigame Kỹ năng | Thời lượng mục tiêu | Kết quả Kỹ thuật |
| :--- | :--- | :--- | :---: | :--- |
| **`ArmorCrackWeld`** *(Hàn nứt giáp)* | Giáp nứt/thủng (`Head`, `Arms`, `Legs`, `Torso`) | Dùng chuột/Analog kéo mỏ hàn hồ quang bám theo đường nứt sáng tốc độ đều (nhanh quá = mối hàn hở; chậm quá = cháy quá nhiệt). | `10–14s` | Hồi `CurrentDurability` tiến gần tới `MaxHealCap` ($M_t$), gắn lại lớp nẹp vá tạm. |
| **`HydraulicLeakBalance`** *(Cân áp thủy lực)* | Rò dầu ống dẫn (`Arms`, `Legs`) | Giữ và nhả nhịp nút van để kìm kim đồng hồ áp suất nằm gọn trong vùng xanh đang thu hẹp qua 3 chu kỳ xả. | `10–13s` | Xóa phạt chậm tốc độ/giảm lực đấm; hồi `+25%–40%` độ bền khớp trong trần $M_t$. |
| **`CoreCoolantPurge`** *(Xả nhiệt lõi)* | Quá tải nhiệt (`TorsoCore`, `Head`) | Bấm chuẩn chuỗi phím định hướng/nhịp (4–6 van tuần hoàn) theo đồng hồ nhịp xả khí nitơ lỏng. | `8–11s` | Đưa `ThermalLoad` từ `90%` về `0%`; hồi `+20%–35%` độ bền lõi. |
| **`JointHotSwap`** *(Thay nóng linh kiện)* | Bộ phận nát trần $M_t < 50\%$ và HLV có mang phụ tùng dự phòng | 4 pha tuần tự: Bấm mở 4 chốt ngàm $\rightarrow$ Rút cụm hỏng $\rightarrow$ Lắp cụm dự phòng đúng khớp xoay $\rightarrow$ Siết lực chốt. | `22–28s` | **Khôi phục `MaxHealCap` lên `85%`** và đặt `CurrentDurability = 85%`! (Tối đa 1–2 phụ tùng dự phòng/trận). |

3. **Bước 3 — Hiệu chuẩn (`Calibration`, ~5–8 giây cuối):**
   - Hai vòng tròn đồng tâm hoặc sóng tín hiệu Sin hội tụ; HLV nhấn xác nhận đúng điểm giao pha 3 lần liên tiếp để cân bằng servo.
   - **Công thức Hồi phục Sau Pit-Stop:**

$$\Delta D_{repaired} = (M_t - D_t) \cdot Q_{minigame} \cdot C_{calib}$$

   - Với $Q_{minigame} \in [0.35,\; 1.00]$ (điểm tay nghề trong minigame) và hệ số hiệu chuẩn $C_{calib}$:
     - **Perfect Calibration (>90%):** $C_{calib} = 1.12$ (tối đa không vượt $M_t$) + **Buff khởi đầu hiệp:** `-15%` nhiệt lượng phát sinh trong 20 giây đầu.
     - **Standard Calibration (60–90%):** $C_{calib} = 1.00$, vận hành chuẩn.
     - **Failed / Hết giờ chưa kịp Calibration:** $C_{calib} = 0.85$ + **Lỗi giật khớp (Calibration Jitter):** `+80ms` độ trễ khởi động cú đấm trong 8 giây đầu hiệp tới.

---

### 3.3. Cơ chế 3: Gượng dậy Sau Knockdown & Hệ thống Liên kết (Knockdown Recovery & Steelbond)

#### Cơ chế Knockdown & Đếm 10 giây
- Giới hạn an toàn: Tối đa **3 lần gượng dậy thành công** mỗi trận (`MaxRecoveries = 3`). Ngã lần thứ 4 = Trọng tài vẫy tay chấm dứt trận đấu ngay lập tức.
- Hệ thống tự động chọn **Tư thế Gượng dậy (`KnockdownRecoveryStyle`)** dựa theo tình trạng vật lý thật của các chi còn lành trên robot:

| Tư thế (`KnockdownRecoveryStyle`) | Điều kiện Bộ phận | Số nhịp Reboot yêu cầu | Cửa sổ Timing gốc (Lần 1) | Thời gian đứng dậy tối thiểu | Đặc trưng Hình ảnh & Chiến thuật |
| :--- | :--- | :---: | :---: | :---: | :--- |
| **`LegThrust`** *(Đạp trụ đứng bật)* | `Legs > 35%` | `6 nhịp` | `240 ms` | `~3.2 giây` | Chống 1 gối bật vọt lên đầy uy lực; đứng dậy hồi sẵn tư thế thủ. |
| **`HandPushUp`** *(Chống tay đẩy thân)* | `Legs <= 35%` VÀ (`LeftArm > 30%` HOẶC `RightArm > 30%`) | `8 nhịp` (2 tay lành) / `10 nhịp` (chỉ còn 1 tay) | `190 ms` | `~5.2–6.6 giây` | Đè hai nắm đấm thép xuống sàn đẩy thân dậy nặng nề, tóe tia lửa ma sát ở cổ tay. |
| **`RollAndStand`** *(Lăn thân lấy đà)* | Cả `Legs <= 35%` VÀ cả 2 tay `<= 30%`, chỉ còn `TorsoCore > 20%` | `11 nhịp` | `145 ms` | `~7.4–8.8 giây` | Lăn lưng tận dụng đà quán tính bẩy khung xương đứng dậy cực kỳ kịch tính ở tiếng đếm 8–9! |

- **Độ khó tăng tiến theo số lần ngã ($k \in \{1, 2, 3\}$):**
  - Tốc độ thanh nhịp tăng: $v_k = v_1 \cdot \big(1 + 0.22 \cdot (k - 1)\big)$
  - Cửa sổ trúng nhịp thu hẹp: $W_k = W_{base} \cdot \big(1 - 0.15 \cdot (k - 1)\big)$
  - Bấm trượt làm tụt `-12%` tiến độ khởi động lại, khung máy rơi phịch xuống sàn mất thêm `0.6s`.

#### Hệ thống Liên kết HLV – Robot (`Coach–Robot Bond`: Cấp 1 $\rightarrow$ Cấp 50)
- **Nguyên tắc chống "Cày cuốc phá game":** Bond gắn chặt với **từng Khung xương riêng lẻ (`Endoskeleton Instance ID`)** chứ không theo tài khoản. Bạn càng gắn bó, tự tay sửa chữa và cùng một cỗ máy chiến đấu qua nhiều giải đấu, mối Liên kết càng sâu sắc.
- **Công thức Kinh nghiệm Liên kết:**

$$XP_{level}(L) = \lfloor 120 \cdot L^{1.45} \rfloor$$

  - Nguồn nhận XP: Hoàn thành hiệp đấu (+35 XP), Sửa Pit-Stop đạt Perfect (+25 XP), Lội ngược dòng sau Knockdown (+50 XP), Thắng trận bằng Combo Lệnh Thoại (+40 XP).
- **Lợi ích Tinh tế (Subtle Mastery Bonuses — Tổng lợi thế thực chiến khóa trần dưới 8%):**
  1. **Đồng điệu Phản xạ Thoại:** Giảm độ trễ thực thi lệnh thoại theo công thức $\Delta t_{voice} = -2.4 \cdot L$ ms (tối đa `-120 ms` ở Cấp 50: robot hiểu ý HLV gần như tức thì).
  2. **Quen tay Cơ khí:** Mở rộng cửa sổ timing trong Minigame Pit-Stop & Knockdown Reboot thêm `+0.2%` mỗi cấp (tối đa `+10%` ở Cấp 50).
  3. **Bản sắc Cá nhân hóa:** Mở khóa hoạt ảnh chào khán giả đặc trưng ở góc đài, hiệu ứng nháy đèn Visor đáp lời khi HLV hô tên chiêu, và huy hiệu khắc laser trên ngực giáp.

---

### 3.4. Cơ chế 4: Điều khiển Lai — Gamepad/Keyboard + Lệnh Thoại + Webcam Pose-Mimic

#### Lớp 1: Điều khiển Trực tiếp (Direct Boxing Controls — Input System)
Ưu tiên phản xạ tức thời (`<16ms`), hỗ trợ chuyển đổi nóng giữa **Gamepad (Xbox/DualSense)** và **Bàn phím + Chuột**:
- **Di chuyển & Bước chân:** Left Stick / `W A S D` (di chuyển theo trục khóa mục tiêu đối thủ).
- **Đòn đánh cơ bản & Hạng nặng:** `LeftJab` (`J` / X), `RightCross` (`K` / Y), `LeftHook` (`U` / LB+X), `RightHook` (`I` / LB+Y), `Uppercut` (`O` / RB+Y), `BodyRip` (`L` / RB+X), `OverdriveHaymaker` (`Space` khi thanh Momentum đầy).
- **Phòng thủ & Né tránh:** `HighGuard` (Giữ `Shift` / LT), `LowGuard` (Giữ `Ctrl` / RT), `SlipLeft` / `SlipRight` (`Q` / `E` hoặc Flick Right Stick).

#### Lớp 2: Hệ thống Lệnh Thoại Chiến thuật (Voice Tactical Commands)
- **Triết lý thiết kế:** Giọng nói con người có độ trễ vật lý 150–250ms, nên **KHÔNG** dùng giọng nói để bấm từng cú đấm đơn lẻ. Thay vào đó, giọng nói là **công cụ chỉ đạo Tổ hợp Chiến thuật (Macro Combos & Tactical Directives)**!
  - Ví dụ HLV hô: *"Búa Kép!"* $\rightarrow$ Robot tự động xâu chuỗi `LeftJab -> RightCross -> LeftHook` với bước áp sát chuẩn xác.
  - Ví dụ HLV hô: *"Phá Trụ!"* $\rightarrow$ `SlipLeft -> BodyRip -> LowHook`.
  - Ví dụ HLV hô: *"Lùi Thủ!"* $\rightarrow$ Lùi bước + giơ `HighGuard` + kích hoạt tản nhiệt nhanh `3 giây`.
- **Giới hạn Slot & Độ thuần thục (`Proficiency 0% -> 100%`):**
  - Mỗi trận chỉ được nạp **4 Slot lệnh** (mở tối đa 6 Slot ở Bond Cấp 30) để buộc HLV phải tính toán bộ bài chiến thuật trước giờ đấu.
  - HLV tự thiết kế chuỗi 2–4 đòn cho mỗi slot và gán cụm từ khẩu lệnh tự chọn.
  - **Đường cong Độ thuần thục:**
    - `0%–29%` *(Chưa ăn khớp)*: Khoảng khựng giữa các đòn trong combo `+110ms`, tốn thêm `+15%` nhiệt lõi.
    - `30%–79%` *(Thành thạo)*: Chuyển nhịp mượt chuẩn, đúng thông số gốc.
    - `80%–100%` *(Đồng bộ Tuyệt đối)*: Rút ngắn khoảng chuyển đòn `-40ms` (Combo Cancel mượt mà), cú chốt cuối combo tăng `+8%` sát thương phá giáp!
- **Kiến trúc Nhận diện Giọng nói 100% Offline (Không tốn phí API Cloud):**
  - *Giai đoạn 0 (Vertical Slice hiện tại):* Dùng `UnityEngine.Windows.Speech.KeywordRecognizer` tích hợp sẵn trên Windows 10/11 (0 MB dung lượng thêm, độ trễ ~150ms) kết hợp **Push-to-Talk (`V`)** + **Phím tắt dự phòng `1–4`** cho máy không gắn micro.
  - *Giai đoạn 1–2 (Bản thương mại hỗ trợ đa ngôn ngữ & Tiếng Việt hoàn chỉnh):* Tích hợp **Sherpa-ONNX (Keyword Spotting / Zipformer Streaming ~35–45 MB)** chạy đa luồng trên CPU (tiêu thụ `<3%` CPU, `0 MB VRAM`) + bộ so khớp âm sắc cá nhân (**MFCC + Dynamic Time Warping — DTW**) cho phép HLV thu âm mẫu 3 lần mọi khẩu lệnh tiếng Việt/tiếng lóng tự chế mà không cần từ điển có sẵn!

#### Lớp 3: Chế độ Vui Webcam Pose-Mimic (Roadmap Phase 2)
- **Tách biệt rõ ràng:** Chỉ mở ở chế độ *Phòng Tập (Sparring)*, *Arcade Fun Mode* và *Custom Rooms* (khóa ở Ranked League để đảm bảo tính công bằng thể thao điện tử).
- **Pipeline Kỹ thuật Local:**
  1. Thu hình webcam qua `WebCamTexture` độ phân giải nhẹ `320x240 @ 30 FPS` (tốn chưa tới 1% GPU).
  2. Đẩy qua mô hình **MediaPipe BlazePose Lite** (chạy nội bộ bằng *Unity Sentis* hoặc *MediaPipeUnityPlugin*, độ trễ suy luận ~22–35ms trên RTX 5050).
  3. Lọc nhiễu rung tay bằng bộ lọc **One-Euro Filter**, đo vận tốc cổ tay dọc trục Z (về phía camera) và góc khuỷu tay/nghiêng vai để phân loại thành các lệnh rời rạc (`HighGuard`, `SlipLeft/Right`, `LeftJab`, `RightCross`, `Hook`, `Uppercut`) — tuyệt đối không ép trực tiếp xương webcam thô lên xương robot (tránh hiện tượng robot vặn xoắn kỳ dị).

---

### 3.5. Cơ chế 5: Hệ thống 5 Góc Máy 3D & Slow-Mo Knockdown Replay

#### 5 Chế độ Camera (`CameraMode` — Điều khiển qua Cinemachine)
1. **`CockpitFirstPerson` (Góc nhìn Thứ nhất Buồng Lái):**
   - Gắn trực tiếp vào `CockpitCameraAnchor` nằm sau khe kính visor đầu robot, có chuyển động lắc nhịp nhẹ theo đầu (*Head-Bob damping 0.35* để tránh say chuyển động).
   - **Hiệu ứng Nứt Kính Động (Diegetic Visor Glass Crack):** Khi `Head` tụt dưới `70%` / `40%` / `15%`, mặt kính xuất hiện 3 tầng vết rạn mạng nhện, tia hồ quang chạy mép kính và bóng mờ lệch màu khi bị đấm trực diện.
2. **`ThirdPersonFighter` (Góc nhìn Đối kháng Thứ ba — Mặc định):**
   - Góc máy lệch nhẹ qua vai phải robot người chơi, luôn giữ cả 2 đấu sĩ trong khung hình bằng `CinemachineTargetGroup`; tự động mở FOV từ `52°` lên `60°` khi tung đòn `OverdriveHaymaker`.
3. **`OverheadTactical` (Góc nhìn Chiến thuật Từ Trên Cao):**
   - Góc nghiêng `65°` từ trên xuống — cho phép nhìn toàn cảnh khoảng cách bước chân, vùng vũng dầu `OilSlick` và tầm quét cánh tay đối thủ.
4. **`BroadcastTV` (Góc quay Truyền hình Thể thao):**
   - Góc ngang hông võ đài với ống kính tele nhẹ (`FOV 38°`), di chuyển dolly mềm theo trung điểm hai võ sĩ như tường thuật trực tiếp giải quyền Anh chuyên nghiệp.
5. **`GarageInspect` (Góc Soi Xưởng Cơ Khí):**
   - Camera quỹ đạo tự do (Orbit + Zoom) dùng trong Hangar và chế độ chuyển đổi 3 lớp hiển thị (`FullArmor` / `DamagedExposed` / `EndoskeletonOnly`) để ngắm chi tiết khung xương bên trong.

#### Thông số Kỹ thuật Bộ đệm Quay Chậm Knockdown (Ring-Buffer Slow-Mo Replay)
Thay vì ghi hình video (ngốn VRAM & gây rớt FPS), hệ thống dùng **Bộ đệm Vòng lưu Snapshot Khớp xương (`Circular Transform Ring-Buffer`)**:
- **Tần số ghi:** `60 Hz`, độ dài lưu trữ: `4.0 giây` gần nhất = **`240 khung hình`**.
- **Dữ liệu mỗi khung hình:** Vị trí & Quaternion của 29 khớp xương (`RobotRigRefs`) × 2 robot + sự kiện tia lửa/bung giáp trong khung đó $\approx 1.6\text{ KB/frame}$.
- **Tổng RAM tiêu thụ:** $240 \times 1.6\text{ KB} \approx \mathbf{384\text{ KB}}$ (gần như bằng 0!).
- **Luồng phát lại khi xảy ra Knockdown / KO:** Đóng băng trận đấu $\rightarrow$ chuyển sang camera quỹ đạo góc thấp cận cảnh cú đấm chí mạng $\rightarrow$ phát ngược/phát chậm `2.2 giây` cuối ở tốc độ **`0.22x`** (nội suy `Vector3.Lerp` & `Quaternion.Slerp` mượt ở mọi tần số quét màn hình) kèm hiệu ứng giảm âm thanh nền (Low-pass Filter) và nhịp Bass nặng.

---

### 3.6. Cơ chế 6: Hệ thống Giải Đấu (Underground vs Official League vs Custom)

| Tiêu chí | **Giải Đấu Ngầm (Underground Circuit)** | **Giải Đấu Chính Thức (Official League)** | **Phòng Tùy Chỉnh (Custom Rooms)** |
| :--- | :--- | :--- | :--- |
| **Bối cảnh & Không khí** | Bãi phế liệu, nhà xưởng bỏ hoang, đèn natri mờ tối, khán giả sát lồng | Đấu trường thể thao ánh sáng chuyên nghiệp, bảng điểm điện tử, trọng tài nghiêm ngặt | Tùy chọn bất kỳ đấu trường nào đã mở khóa |
| **Luật Linh kiện & Cân Hạng** | Tự do (No Weight Cap / Cho phép linh kiện độ chế rủi ro cao) | **Kiểm định Thùng Máy (Crate Weigh-in)** + giới hạn **Ngân sách Điểm Linh kiện (Part-Point Budget — PPB)** theo hạng cân (vd: Hạng Trung $\le 1000\text{ PP}$, Hạng Nặng $\le 1500\text{ PP}$) | Chủ phòng tự thiết lập luật |
| **Bẫy Võ Đài (`ArenaHazardMode`)** | **`OilSlick`** (giảm ma sát sàn 75%, trượt ngã khi chân yếu), **`Rain`** (mát lõi -20% nhưng giật điện +25% sát thương khi lộ khung xương), *Lồng Thép* (Phase 2) | Chỉ thi đấu trên mặt sàn khô chuẩn **`Dry`**, công bằng kỹ thuật 100% | Tự bật/tắt bẫy sân & thời tiết |
| **Cấu trúc & Phần thưởng** | Đấu thách đấu chuỗi thắng + **Cược Linh kiện (Part Betting)** có xác nhận 2 lớp & giới hạn chênh lệch giá trị cược $\le 15\%$ | Đấu loại trực tiếp Bracket 8/16/32 người theo mùa giải, Cúp vô địch, danh hiệu & điểm Xếp hạng | Giao hữu, luyện Sparring AI, chế độ vui Webcam Pose-Mimic |
| **Luật Dừng Trận** | Phóng khoáng (đánh tới khi KO hoặc gục hẳn) | Nghiêm ngặt (áp dụng đầy đủ `TechnicalInspectionTKO` và kiểm tra an toàn cuối hiệp) | Tùy chọn |

---

### 3.7. Cơ chế 7: Kinh tế Công bằng — Không P2W, Không Gacha & Chống RMT

#### 1. Giá cố định & Thiết kế Đánh đổi Ngang Hàng (Fixed-Price Sidegrades)
- Toàn bộ linh kiện bày bán minh bạch bằng **Scrap Credits** kiếm được qua thi đấu. **Không có Lootbox, không quay số ngẫu nhiên (0% Gacha), không bán linh kiện tăng sức mạnh bằng tiền thật.**
- Mọi linh kiện đều tuân thủ **Tổng Ngân sách Chỉ số Cố định (Balanced Trade-off Curve)** — mạnh mặt này bắt buộc phải yếu mặt kia:

| Loại Linh kiện (Ví dụ Nhóm Tay Đấm) | Giá cố định | Sát thương Phá giáp | Tốc độ Vung đòn | Nhiệt lượng Sinh ra | Độ bền Giáp | Phong cách Phù hợp |
| :--- | :---: | :---: | :---: | :---: | :---: | :--- |
| **Cụm Piston Búa Nặng** *(Heavy Hydraulic)* | `2,400 SC` | **`+25%`** | `-18%` | `+15%` | `+15%` | Áp sát phá giáp, hạ gục nhanh |
| **Cụm Servo Hợp kim Nhẹ** *(Agile Carbon)* | `2,400 SC` | `-15%` | **`+22%`** | **`-15%`** | `-20%` | Đánh điểm Jab/Cross tốc độ cao, cấu rỉa |
| **Cụm Thủy lực Cân bằng** *(Standard MK-IV)* | `1,800 SC` | `0%` | `0%` | `0%` | `+5%` | Toàn diện, dễ kiểm soát cho người mới |
| **Cụm Xung Nhiệt Quá Tải** *(Thermal Knuckle)* | `2,800 SC` | `+18%` *(+30% lên Core)* | `-5%` | `+35%` *(rủi ro cao)* | `-10%` | Đánh cược kết thúc bằng Core Overheat |

#### 2. Hao mòn Cấu trúc (Part Lifespan / Wear — Van xả Kinh tế Tự nhiên)
- Nếu linh kiện dùng vĩnh viễn không hỏng, nền kinh tế sau 3 tháng sẽ bão hòa hoàn toàn.
- Mỗi linh kiện có thanh **Mỏi Cấu Trúc (`Structural Fatigue`: `0% -> 100%`)**, tăng trung bình `2.5%–4.5%` mỗi trận (tăng nhanh hơn nếu để bộ phận đó bị đánh nát lộ khung xương).
- Khi đạt `100% Fatigue`, linh kiện **không bị xóa sổ gây ức chế**, mà chuyển sang trạng thái *Lão hóa*: trần độ bền khởi đầu giảm còn `70%` (vẫn dùng đánh giải Ngầm/luyện tập được, hoặc tháo rã lấy lại **35% Scrap Credits** tái chế mua linh kiện mới).

#### 3. Giao dịch Người chơi (P2P Trading) & Hàng rào Chống RMT (Anti-RMT)
1. **Biên độ Giá Niêm yết (Price Corridor):** Khi rao bán trên Chợ Linh Kiện, giá chỉ được đặt trong biên độ **`[70% – 130%]`** giá trị thực còn lại sau hao mòn $\rightarrow$ chặn triệt để chiêu đăng bán rác giá 1 triệu để chuyển tiền lậu.
2. **Thuế Giao dịch (Market Tax):** `8%` Scrap Credits mỗi giao dịch thành công (van xả chống lạm phát).
3. **Khóa Chuyển nhượng (Trade Cooldown):** Linh kiện vừa mua hoặc thắng cược bị khóa giao dịch trong **`7 ngày`** $\rightarrow$ chống đầu cơ lũng đoạn chợ (flipping bot).
4. **Cơ chế Đổi trực tiếp 1-1:** Chỉ mở giữa hai tài khoản kết bạn $\ge 14$ ngày và tổng giá trị định mức hai bên chênh lệch không quá `20%`.
5. **Nguồn thu Bền vững (Ethical Cosmetics Only):** Sơn công nghiệp weathering, tem đấu đội, màu tia lửa plasma/hổ phách, họa tiết kính buồng lái, đồng phục HLV và góc đài — **tuyệt đối không cộng bất kỳ chỉ số chiến đấu nào**.

---

## 4. KIẾN TRÚC KỸ THUẬT UNITY 6 & NGÂN SÁCH HIỆU NĂNG RTX 5050

### 4.1. Kiến trúc Mô-đun Hướng Sự kiện (`Steelbond.Core` Architecture)
Để một lập trình viên solo có thể phát triển dự án lớn mà code không biến thành "mì Ý" (Spaghetti Code), toàn bộ dự án `c:\PRJ5\Steelbond` tuân thủ kiến trúc **Event-Driven Decoupled Modules** — các hệ thống gameplay **không bao giờ tham chiếu trực tiếp vào nhau**, mà chỉ giao tiếp thông qua tầng hợp đồng lõi `Steelbond.Core` (`CombatEvents`, `GameInterfaces`, `ServiceHub`).

```mermaid
flowchart TD
    Core["Steelbond.Core (RobotTypes, RobotRigRefs, CombatEvents, ServiceHub)"]
    Art["Scripts/RobotArt (Procedural 3-Layer Assembly: IroncladMkIV & ObsidianRex)"]
    Combat["Scripts/Combat (Damage, UFC-5 Cap, Hitbox, Pit-Stop, Knockdown)"]
    AI["Scripts/AI (Tactical Boxer AI & Difficulty Profiles)"]
    Voice["Scripts/Voice (Offline Keyword Recognizer & Combo Slots)"]
    Cam["Scripts/Camera (5 Cinemachine Modes & Ring-Buffer Replay)"]
    Arena["Scripts/Arena (Ring Deck, OilSlick/Rain Hazards, Lighting)"]
    VFXAudio["Scripts/VFX & Audio (Sparks, Oil Mist, Procedural Metal SFX)"]
    UI["Scripts/UI & GameFlow (HUD, Cockpit Glass, Pit-Stop UI, Match FSM)"]

    Art --> Core
    Combat --> Core
    AI --> Core
    Voice --> Core
    Cam --> Core
    Arena --> Core
    VFXAudio --> Core
    UI --> Core
```

#### Bản đồ Chuyển đổi Tư duy cho Lập trình viên Java / JavaScript
Bạn đã có sẵn lợi thế cực lớn về tư duy lập trình! Hãy ánh xạ các khái niệm Unity C# sang kiến thức Java/JS quen thuộc:
- **`MonoBehaviour`** $\approx$ một *Component Class* (giống React Component có vòng đời `Awake/Start` như `componentDidMount`, `Update` chạy mỗi khung hình, `FixedUpdate` chạy theo nhịp vật lý 60Hz).
- **`ScriptableObject`** $\approx$ file cấu hình **JSON / DTO** có kiểu dữ liệu tĩnh lưu trực tiếp dưới dạng Asset (dùng lưu bảng chỉ số linh kiện, đòn đánh, thông số robot mà không cần sửa code).
- **`CombatEvents` (Static C# `event Action<T>`)** $\approx$ **EventEmitter / Pub-Sub** trong JavaScript. Ví dụ: `Combat` chỉ cần gọi `CombatEvents.RaiseHitLanded(hitInfo)`; bên `VFX` tự nghe để tóe tia lửa, bên `Audio` tự phát tiếng va chạm thép, bên `Camera` tự rung màn hình, bên `UI` tự cập nhật màu bộ phận — hoàn toàn độc lập!
- **`ServiceHub` + `GameInterfaces`** (`IRobotFactory`, `ICameraDirector`, `IReplaySystem`, `IVoiceCommandSystem`...) $\approx$ mô hình **Dependency Injection / Service Locator** tối giản trong Java Spring Boot.

#### Cấu trúc Thư mục Chuẩn Dự án (`Assets/Steelbond/`)
- `Scenes/`: `SteelbondArena.unity` (Scene chiến đấu & kiểm định trung tâm).
- `Settings/`: `ArenaPostProcessProfile.asset` (Global Volume URP chuẩn điện ảnh).
- `Scripts/Core/`: Hợp đồng lõi không phụ thuộc ngoài (`RobotTypes.cs`, `RobotRigRefs.cs`, `CombatEvents.cs`, `GameInterfaces.cs`).
- `Scripts/RobotArt/`: Hệ thống dựng robot 3 lớp (Endoskeleton + Functional + Detachable Armor) cho `IroncladMkIV` & `ObsidianRex`.
- `Scripts/Combat/`, `Scripts/AI/`, `Scripts/Arena/`, `Scripts/Camera/`, `Scripts/VFX/`, `Scripts/Audio/`, `Scripts/Voice/`, `Scripts/UI/`, `Scripts/GameFlow/`: Các module chức năng độc lập.
- `Shaders/`, `Materials/`, `Textures/`, `Meshes/`, `Prefabs/`: Tài nguyên đồ họa.

### 4.2. Ngân sách Hiệu năng & Phần cứng cho NVIDIA RTX 5050 (8 GB VRAM) / 16 GB RAM

Mục tiêu hiệu năng vận hành của STEELBOND được đặt cực kỳ thực tế và dư dả để đảm bảo **không bao giờ rớt khung hình khi tung tia lửa hay kích hoạt mưa**:

| Hạng mục Kỹ thuật | Mục tiêu Ngân sách (Target Budget) | Giải thích & Quy tắc Kiểm soát |
| :--- | :--- | :--- |
| **Tốc độ Khung hình (FPS)** | **`1080p @ 120 FPS`** (`<= 8.3ms/frame`) / **`1440p @ 75–90 FPS`** | Sàn tối thiểu tuyệt đối không bao giờ rơi dưới `60 FPS` kể cả lúc bung giáp + mưa + Replay. |
| **Ngân sách Đa giác (Triangles)** | **Robot:** `25,000 – 45,000 tris/con` (cả 3 lớp) <br> **Võ đài & Khán đài:** `< 90,000 tris` <br> **Tổng cảnh:** `< 180,000 tris` | RTX 5050 xử lý cực nhẹ dưới 200k tris; ưu tiên hình khối góc cạnh sắc sảo + normal map thay vì chia lưới thừa. |
| **Draw Calls & Batching** | **`< 250 Draw Calls`** toàn cảnh | Bật **URP SRP Batcher** (mặc định Unity 6) + gộp vật liệu PBR dùng chung giữa các tấm giáp và bộ phận khung xương. |
| **Ngân sách VRAM (8 GB)** | **Tổng Runtime `<= 3.8 GB`** (còn trống >4 GB cho Editor/OS) | Textures: `~1.4 GB` (tối đa 2K cho robot, nén BC7); HDR/MSAA 4x/Shadow Cascades 2048px: `~0.9 GB`; Meshes/VFX/Audio: `~0.6 GB`; Engine overhead: `~0.9 GB`. |
| **Ngân sách RAM (16 GB)** | **Runtime `<= 4.5 GB`** / **Editor + IDE `<= 10.5 GB`** | Dùng Object Pooling cho tia lửa, khói, mảnh giáp bung; Ring-Buffer Replay chỉ tốn `384 KB` RAM; Voice model offline dưới `50 MB`. |
| **Cấu hình Đồ họa URP** | **HDR On, MSAA 4x, Soft Shadows (4 Cascades), SSAO, ACES Filmic, Bloom (`Threshold 0.95`, `Intensity 0.45`)** | Đảm bảo độ tương phản kim loại tối – tia lửa sáng rực mà không làm lóa mờ HUD. |

---

## 5. LỘ TRÌNH PHÁT TRIỂN THỰC TẾ CHO SOLO BEGINNER (PHASED ROADMAP)

Một dự án game thành công không được xây từ lớn ra nhỏ, mà được xây theo **các cột mốc chơi được (Playable Milestones)**. Dưới đây là lộ trình 5 giai đoạn thực tế dành cho bạn (giả định dành 15–20 giờ/tuần):

```mermaid
flowchart LR
    P0["Phase 0: Vertical Slice (Hiện tại)"] --> P1["Phase 1: Combat MVP (Tháng 1-3)"]
    P1 --> P2["Phase 2: Career & Pit-Stop Sâu (Tháng 4-7)"]
    P2 --> P3["Phase 3: Online PvP & Economy (Tháng 8-12)"]
    P3 --> P4["Phase 4: Steam Early Access (Tháng 13-18)"]
```

### Phase 0 — Vertical Slice (ĐANG ĐƯỢC XÂY DỰNG NGAY BÂY GIỜ trong `c:\PRJ5\Steelbond`!)
- **Mục tiêu:** Chứng minh toàn bộ ý tưởng cốt lõi của STEELBOND hoạt động thực sự trong Unity 6 URP chỉ trong 1 vòng đấu đầy đủ.
- **Thành phẩm:**
  - Dự án Unity 6 (`6000.6.7f1`) URP chuẩn cấu hình đồ họa công nghiệp, sạch lỗi biên dịch.
  - 2 Robot nguyên bản cấu trúc 3 lớp chi tiết (`IroncladMkIV` & `ObsidianRex`) có khả năng soi khung xương & bung giáp theo hư hại.
  - Đấu Boxing 3D hư hại 5 bộ phận, trần hồi phục UFC-5, 4 điều kiện KO/TKO, AI đối thủ phản ứng theo bộ phận hư hại.
  - Hệ thống Pit-Stop 60 giây có đủ 3 bước & 4 loại minigame sửa chữa, Knockdown Reboot 3 tư thế, 5 góc Camera (có nứt kính buồng lái), Slow-Mo Knockdown Replay, Lệnh Thoại chiến thuật (có fallback phím số) và 3 chế độ sàn đấu (`Dry` / `OilSlick` / `Rain`).

### Phase 1 — Combat MVP & Làm chủ Công cụ (Tháng 1 – Tháng 3)
- **Mục tiêu:** Biến bản Vertical Slice thành trải nghiệm đấm bốc 3D "sướng tay" ngang tầm game Indie thương mại và giúp bạn làm chủ hoàn toàn C# Unity.
- **Công việc chính:**
  - Tinh chỉnh *Game Feel*: độ trễ đòn, khung hình phản công (Counter Window), âm thanh kim loại đa tầng (thép mỏng, titan đặc, thủy lực xì hơi).
  - Nâng cấp nhận diện giọng nói sang **Sherpa-ONNX offline** hỗ trợ Tiếng Việt mượt mà + bảng tự ghi âm khẩu lệnh.
  - Đóng gói bản **Playtest Offline** gửi 10–15 bạn bè đánh thử với AI (3 cấp độ) để thu thập phản hồi về cân bằng sát thương & độ khó Pit-Stop.

### Phase 2 — Career Mode, Xưởng Lắp Ráp & Webcam Fun Mode (Tháng 4 – Tháng 7)
- **Mục tiêu:** Hoàn thiện vòng lặp chơi dài hơi Offline (*Đánh giải $\rightarrow$ Kiếm Scrap Credits $\rightarrow$ Mua & Lắp linh kiện Sidegrade $\rightarrow$ Nuôi Bond*).
- **Công việc chính:**
  - Xây dựng **Xưởng Hangar 3D** cho phép lắp đổi 12–16 cụm linh kiện đánh đổi (tay, chân, giáp, lõi) và hệ thống hao mòn `Structural Fatigue`.
  - Hoàn thiện chế độ sự nghiệp **Underground Circuit** (cược linh kiện với AI, thêm sân Lồng Thép) và **Official League** (Kiểm định thùng máy PPB & nhánh Bracket 8 đấu sĩ).
  - Triển khai hệ thống **Bond Cấp 1–50** + lưu trữ Save File cục bộ.
  - Tích hợp **Webcam Pose-Mimic (MediaPipe BlazePose Lite)** cho chế độ Sparring/Fun Mode.

### Phase 3 — Multiplayer 1v1 & Nền Kinh tế Thử nghiệm (Tháng 8 – Tháng 12)
- **Mục tiêu:** Đưa STEELBOND lên trực tuyến an toàn mà không bị vỡ cân bằng hay gian lận.
- **Công việc chính:**
  - Bước 3A: Làm **Custom Rooms 1v1 PvP** trước (dùng Unity Netcode / Photon Fusion + Relay để không tốn tiền thuê máy chủ chuyên dụng ngay từ đầu).
  - Bước 3B: Kết nối Backend dữ liệu (PlayFab / Supabase) lưu kho đồ phía Server để chống hack chỉ số.
  - Bước 3C: Mở **Chợ Linh Kiện & P2P Trading** ở Closed Beta có đủ biên độ giá, thuế 8% và cooldown 7 ngày; tinh chỉnh cân bằng kinh tế theo dữ liệu thực tế.

### Phase 4 — Steam Early Access & Mở rộng Nội dung (Tháng 13 – Tháng 18)
- Phát hành bản **Demo miễn phí** tại *Steam Next Fest* (gồm 2 khung máy, 1 giải Ngầm, 1v1 bạn bè) để gom Wishlist.
- Ra mắt Early Access với 5–6 khung xương nguyên bản, 40+ linh kiện Sidegrade, bảng xếp hạng mùa giải và gói Cosmetics chuẩn thẩm mỹ công nghiệp.

---

### Phụ lục: Checklist 7 Ngày Đầu Làm Quen Dự án (Dành riêng cho Dev Java/JS)
1. **Ngày 1:** Mở `c:\PRJ5\Steelbond` trong Unity 6, nhấn **Play**, trải nghiệm toàn bộ 5 góc máy, chế độ soi giáp (`FullArmor` / `DamagedExposed` / `EndoskeletonOnly`) và đánh thử 1 trận hoàn chỉnh.
2. **Ngày 2:** Đọc 4 file lõi trong `Assets/Steelbond/Scripts/Core/` (`RobotTypes.cs`, `RobotRigRefs.cs`, `CombatEvents.cs`, `GameInterfaces.cs`) — bạn sẽ thấy cấu trúc y hệt Java Interfaces & Events!
3. **Ngày 3:** Thử tự tay chỉnh 1 thông số sát thương hoặc hệ số $\alpha_p$ trong module `Combat`, lưu file, xem Unity tự biên dịch lại trong 3 giây và cảm nhận sự khác biệt ngay trong game.
4. **Ngày 4–5:** Tìm hiểu Inspector của `RobotRigRefs` và đối chiếu với tài liệu `ROBOT_DESIGN_BIBLE.md` để hiểu cách gắn 3 lớp khung xương – chức năng – giáp rời.
5. **Ngày 6–7:** Thử tự tạo 1 tổ hợp combo mới cho Voice Command và điều chỉnh độ sáng đèn Rim-light của võ đài trong Scene `SteelbondArena.unity`.
