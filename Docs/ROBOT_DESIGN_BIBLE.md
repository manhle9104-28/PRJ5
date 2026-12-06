# STEELBOND – LIÊN KẾT THÉP
## ROBOT DESIGN BIBLE & ARENA ART DIRECTION / KINH THÁNH THIẾT KẾ ROBOT & MỸ THUẬT VÕ ĐÀI

> **Target Engine & Pipeline:** Unity 6 (`6000.6.7f1`) — Universal Render Pipeline (URP) Lit PBR (`HDR On`, `ACES Filmic Tonemapping`, `Bloom Threshold 0.95 / Intensity 0.45`, `SSAO`, `MSAA 4x`, `4 Shadow Cascades`)  
> **Contract Compatibility:** 1:1 aligned with `Steelbond.Core.RobotRigRefs`, `BodyPartId`, `RobotModelId`, `ArmorInspectMode`, and `ArenaHazardMode`  
> **IP Compliance:** 100% Original Industrial-Boxing Mechanical IP — unique silhouettes, anatomy, naming, colorways, and emblems.

---

## 1. DESIGN PHILOSOPHY & 3-LAYER MECHANICAL ARCHITECTURE / TRIẾT LÝ TẠO HÌNH & CẤU TRÚC 3 LỚP

Every combatant in **STEELBOND** is engineered like a real-world heavy industrial boxing machine—never a hollow plastic shell. Every limb (`Head`, `TorsoCore`, `LeftArm`, `RightArm`, `Legs`) MUST be constructed in **3 physically distinct, cleanly separated nested layers** so that `RobotRigRefs.SetArmorInspectMode(ArmorInspectMode)` and runtime `ApplyPartVisualDamage(...)` work seamlessly:

| Layer Prefix | Layer Name / Tên Lớp | Always Visible? | Purpose / Chức Năng |
| :--- | :--- | :---: | :--- |
| **`Endo_`** | **Layer 1: Internal Titanium Endoskeleton** *(Khung xương Titan bên trong)* | **YES** (visible in all modes; hero showcase in `EndoskeletonOnly`) | Structural core: stacked vertebrae, curved ribcage, spinning reactor turbine, telescoping dual-cylinder hydraulic actuators, braided cables, copper-wound servo motors. |
| **`Func_`** | **Layer 2: Functional Mechanical Sub-Assemblies** *(Cụm cơ khí chức năng)* | **YES** (exposed in `DamagedExposed` & `EndoskeletonOnly`) | Working boxing hardware: shock-absorbing pistons, forearm dampeners, knuckle striking rams, radiator vents, ankle stabilizer struts, recessed optic lenses. |
| **`Armor_`** | **Layer 3: Detachable Outer Armor Shell** *(Vỏ giáp rời bắt bu-lông)* | **Dynamic** (hidden in `EndoskeletonOnly`; partially popped in `DamagedExposed` / combat) | Registered in `RobotRigRefs` as `ArmorPlateEntry` items per `BodyPartId` with saved local rest pose so plates fly off with Rigidbody physics + sparks at damage thresholds (**Tier 1: >= 40% damage** detaches secondary trim; **Tier 2: >= 70% damage** blows off primary armor plate) and cleanly re-attach on `ResetAllArmorAndVisuals()`. |

---

## 2. STANDARDIZED 29-JOINT METRIC RIG / HỆ KHỚP CHUẨN HÓA 29 ĐIỂM (`RobotRigRefs`)

All coordinates are in **meters (Unity local space, +Y Up, +Z Forward, +X Right)** for a neutral boxing-ready standing pose (`Feet planted at Y = 0.00`). Technical artists and procedural riggers should align joint pivots directly to these metric landmarks:

| `RobotRigRefs` Joint | `BodyPartId` | `IRONCLAD MK-IV` (2.35 m) `(X, Y, Z)` | `OBSIDIAN REX` (2.52 m) `(X, Y, Z)` | Primary Articulation & Notes |
| :--- | :--- | :---: | :---: | :--- |
| `Root` | — | `(0.00, 0.00, 0.00)` | `(0.00, 0.00, 0.00)` | Ground pivot at center of stance |
| `Pelvis` | `Legs` | `(0.00, 1.12, 0.00)` | `(0.00, 1.20, 0.00)` | Heavy hydraulic hip block |
| `Spine` | `TorsoCore` | `(0.00, 1.30, -0.02)` | `(0.00, 1.40, -0.02)` | Lower stacked vertebrae hinge (pitch/yaw/twist) |
| `ChestCore` | `TorsoCore` | `(0.00, 1.66, 0.02)` | `(0.00, 1.78, 0.03)` | Ribcage & core reactor housing |
| `ReactorTurbine` | `TorsoCore` | `(0.00, 1.64, 0.14)` | `(0.00, 1.76, 0.18)` | Continuous Z-axis spinning core (`180°–720°/s` by heat) |
| `Neck` | `Head` | `(0.00, 1.96, 0.02)` | `(0.00, 2.11, 0.03)` | Dual hydraulic neck pistons + braided data cable |
| `Head` | `Head` | `(0.00, 2.12, 0.04)` | `(0.00, 2.28, 0.05)` | Armored visor cranium (top crown `2.35m` / `2.52m`) |
| `CockpitCameraAnchor` | `Head` | `(0.00, 2.15, 0.18)` | `(0.00, 2.31, 0.21)` | 1st-person camera eye mount directly behind visor glass |
| `LeftShoulder` / `RightShoulder` | `LeftArm` / `RightArm` | `(±0.44, 1.84, 0.00)` | `(±0.52, 1.98, 0.00)` | Heavy servo drum + pauldron mount |
| `LeftUpperArm` / `RightUpperArm` | `LeftArm` / `RightArm` | `(±0.49, 1.66, 0.02)` | `(±0.58, 1.78, 0.02)` | Dual-cylinder bicep hydraulic shaft |
| `LeftElbow` / `RightElbow` | `LeftArm` / `RightArm` | `(±0.51, 1.42, 0.04)` | `(±0.60, 1.52, 0.05)` | Exposed copper-wound rotary servo joint |
| `LeftForearm` / `RightForearm` | `LeftArm` / `RightArm` | `(±0.50, 1.24, 0.14)` | `(±0.59, 1.32, 0.16)` | Reinforced boxing gauntlet + recoil pistons |
| `LeftFist` / `RightFist` | `LeftArm` / `RightArm` | `(±0.48, 1.12, 0.28)` | `(±0.57, 1.18, 0.32)` | Impact knuckle block & Swept Hitbox origin |
| `LeftHip` / `RightHip` | `Legs` | `(±0.22, 1.08, 0.00)` | `(±0.26, 1.16, 0.00)` | Ball-bearing titanium pelvic socket |
| `LeftThigh` / `RightThigh` | `Legs` | `(±0.24, 0.84, 0.02)` | `(±0.28, 0.90, 0.02)` | Heavy quad twin-piston frame |
| `LeftKnee` / `RightKnee` | `Legs` | `(±0.25, 0.56, 0.04)` | `(±0.29, 0.60, 0.05)` | Armored double-hinge knee actuator |
| `LeftShin` / `RightShin` | `Legs` | `(±0.25, 0.30, -0.02)` | `(±0.29, 0.32, -0.02)` | Hydraulic calf thruster & shin guard |
| `LeftFoot` / `RightFoot` | `Legs` | `(±0.26, 0.08, 0.06)` | `(±0.30, 0.09, 0.07)` | Clamped industrial rubber-steel boxing boot |

> **VFX Anchor Standard:** Every `BodyPartId` must host at least 1–2 dedicated VFX child anchors (`Vfx_Head`, `Vfx_TorsoCore`, `Vfx_LeftArm`, `Vfx_RightArm`, `Vfx_Legs`) positioned on the exposed endoskeleton junction so sparks, hydraulic mist, and overheating steam always emit from believable mechanical rupture points.

---

## 3. MODEL 1 BLUEPRINT: `IRONCLAD MK-IV` ("RÈN THÉP")
### Underdog Scrapyard Brawler (Player Default) / Chiến Binh Bãi Phế Liệu (Mặc Định Người Chơi)

### 3.1. Identity, Silhouette & Proportions / Bản Sắc & Tỷ Lệ Hình Khối
- **Archetype:** Rugged, bolted-together shipyard hydraulic chassis retrofitted by a dedicated coach into a tenacious orthodox counter-brawler.
- **Silhouette Hook (Instant Readability at 10m):** **Asymmetric Boxer Profile** — an oversized, heavily riveted **Left Shoulder Shield Guard** (`+0.08m` wider, `+0.05m` taller with diagonal hazard stripes) built for shoulder-roll defense, paired with a leaner, coiled **Right Punching Arm** built for explosive crosses.
- **Metric Proportions:**
  - **Total Height:** **`2.35 m`**
  - **Outer Shoulder Span:** **`1.16 m`** (Left outer edge `-0.62 m`, Right outer edge `+0.54 m`)
  - **Chest Volume:** `0.72 m` wide × `0.56 m` deep × `0.62 m` tall
  - **Fist Knuckle Block:** `0.24 m (W) × 0.22 m (H) × 0.28 m (L)`
  - **Footprint:** `0.26 m (W) × 0.44 m (L)` with front toe-hinge grip pads
  - **Visual Weight Feel:** Dense, compact, blue-collar industrial (~480 kg implied mass).

### 3.2. Three-Layer Anatomical Construction Breakdown / Cấu Tạo Chi Tiết 3 Lớp

1. **`Head` (Đầu & Kính Buồng Lái):**
   - `Endo_`: Compact titanium sensor skull box, dual vertical rear neck hydraulic rods, braided matte-black optic cable bundle feeding into spine, micro-cooling copper fins on temples.
   - `Func_`: Deeply recessed wide horizontal **Cyan Visor Slit** (`0.22 m × 0.045 m`) housing an internal glowing optic camera bar + armored chin-guard sensor grille.
   - `Armor_` *(2 detachable plates)*:
     - `Armor_Head_BrowPlate` *(Tier 1 detach @ 45% dmg)*: Bolted weathered cobalt-steel brow visor hood with stenciled unit code `MK-IV`.
     - `Armor_Head_JawGuard` *(Tier 2 detach @ 75% dmg)*: Heavy chamfered gunmetal cheek & jaw bumper plates with bolted rivets.

2. **`TorsoCore` (Thân Trên & Lõi Plasma Cobalt):**
   - `Endo_`: **5 stacked articulated titanium spine vertebrae** visible from the back and waist gap; **4 pairs of curved structural titanium ribs** arching forward around the open chest cavity; central **Spinning Cobalt Plasma Core** (`ReactorTurbine`: 6-blade inner rotor surrounded by glowing cyan plasma coils inside a protective wire-mesh cage); waist twin diagonal stabilizer hydraulic cylinders.
   - `Func_`: Twin rear dorsal heat-sink exhaust pipes, shoulder yoke girder bar, copper-wound thoracic power bus bars.
   - `Armor_` *(3 detachable plates)*:
     - `Armor_Torso_ChestLeft` & `Armor_Torso_ChestRight` *(Tier 1 / Tier 2 detach)*: Bolted beveled gunmetal & cobalt-steel pectoral plates leaving a central diamond/hex aperture so the **spinning cobalt core** is visible even at `FullArmor`!
     - `Armor_Torso_BackCowl` *(Tier 2 detach)*: Heavy vented engine cowling over the upper spine with bolted lift-rings.

3. **`LeftArm` (Tay Trái — Tay Khiên & Jab):**
   - `Endo_`: Massive shoulder rotary housing with exposed **copper-wound servo motor drum**, twin telescoping chrome hydraulic actuators running down bicep and forearm, flexible braided dark rubber-steel hoses looping across the elbow hinge.
   - `Func_`: Forearm recoil shock damper rod + **Heavy Piston Knuckles** (2 oversized gleaming chrome horizontal impact pistons embedded in the knuckle face that compress/snap on impact).
   - `Armor_` *(3 detachable plates)*:
     - `Armor_LeftArm_ShieldPauldron` *(Signature Asymmetric Guard — Tier 2 detach)*: Thick layered gunmetal/cobalt shoulder buckler with **diagonal industrial yellow/black hazard stripes** along the lower beveled rim and 6 hexagonal steel bolts.
     - `Armor_LeftArm_ForearmCuff` *(Tier 1 detach)*: Thick octagonal boxing gauntlet sleeve with welded scrap-patch plate and hazard-stripe wrist band.
     - `Armor_LeftArm_BicepGuard` *(Tier 1 detach)*: Curved bolted outer bicep shroud.

4. **`RightArm` (Tay Phải — Tay Uy Lực Cross/Hook):**
   - `Endo_`: Matching titanium frame + exposed copper-wound shoulder & elbow servo coils + thicker high-pressure chrome hydraulic power piston on the tricep + braided hydraulic pressure lines.
   - `Func_`: Reinforced torque stabilizer bar + **Heavy Piston Knuckles** (twin chrome striking pistons with scorched impact collars).
   - `Armor_` *(3 detachable plates)*:
     - `Armor_RightArm_Pauldron` *(Compact Angled Shoulder Cap — Tier 2 detach)*: Streamlined weathered cobalt-steel cap allowing maximum punching swing clearance.
     - `Armor_RightArm_ForearmCuff` *(Tier 1 detach)*: Heavy chamfered gunmetal punching cuff with bolted knuckle bumper.
     - `Armor_RightArm_ElbowCap` *(Tier 1 detach)*: Sloped steel elbow shield.

5. **`Legs` (Khung Chậu & Trụ Chân Thủy Lực):**
   - `Endo_`: Boxed titanium pelvic axle, heavy dual-cylinder hydraulic thigh assemblies, exposed copper-wound knee & hip servo motors, twin rear calf hydraulic thrust pistons, braided hydraulic lines strapped along shins.
   - `Func_`: Dual shock-absorbing ankle pistons + wide articulated split-toe steel boots with grooved vulcanized rubber grip soles.
   - `Armor_` *(4 detachable plates — 2 per leg)*:
     - `Armor_Legs_ThighL` / `Armor_Legs_ThighR` *(Tier 1 detach)*: Bolted gunmetal outer thigh armor plates with industrial stencil markings.
     - `Armor_Legs_ShinL` / `Armor_Legs_ShinR` *(Tier 2 detach)*: Sloped cobalt-steel shin greaves with bolted knee bumpers and lower yellow/black hazard stripe trim.

### 3.3. `IRONCLAD MK-IV` Exact Hex Color Palette & Unity URP Lit PBR Targets

| Material Slot Name | Surface Role | Base Color Hex | Metallic (`0–1`) | Smoothness (`0–1`) | Emission HDR Color & Intensity |
| :--- | :--- | :---: | :---: | :---: | :--- |
| `Mat_Ironclad_ArmorGunmetal` | Primary weathered steel shell plates | **`#3A4048`** | `0.82` | `0.42` | None |
| `Mat_Ironclad_ArmorCobalt` | Secondary bolted cobalt-steel accents (chest/shoulder/shins) | **`#254A6B`** | `0.78` | `0.46` | None |
| `Mat_Ironclad_HazardYellow` | Industrial caution stripes (paired with `#16181C` black stripes) | **`#E2A418`** | `0.28` | `0.48` | None |
| `Mat_Endo_Titanium` | Internal endoskeleton spine, ribcage, structural bones | **`#6E7782`** | `0.90` | `0.56` | None |
| `Mat_Endo_HydraulicChrome` | Telescoping actuator rods & piston knuckles | **`#C8D2DC`** | `0.98` | `0.88` | None |
| `Mat_Endo_CopperCoil` | Exposed copper-wound servo motors & thermal bus | **`#B86432`** | `0.92` | `0.62` | None |
| `Mat_Endo_BraidedCable` | Hydraulic hoses, rubber treads, joint boots | **`#1A1D21`** | `0.12` | `0.30` | None |
| `Mat_Ironclad_VisorCoreCyan` | Recessed head visor slit & spinning plasma turbine | **`#18E0FF`** | `0.10` | `0.90` | **`#18E0FF` @ HDR `3.2`** *(shifts to `#FF5A1F` @ `4.5` on Overheat!)* |

### 3.4. `IRONCLAD MK-IV` — 3 Visual Damage States Per Limb (`ApplyPartVisualDamage`)

| `BodyPartId` | **State 0: Optimal (`0%–34%` dmg)** | **State 1: Damaged (`35%–69%` dmg)** | **State 2: Exposed/Critical (`70%–100%` dmg)** |
| :--- | :--- | :--- | :--- |
| **`Head`** | Full brow hood & jaw guard intact; steady bright cyan visor (`#18E0FF`); clean Cockpit glass. | `Armor_Head_BrowPlate` pops off exposing skull frame; visor flickers intermittently; micro-sparks on temple; **Cockpit Glass Crack Lv 1–2**. | `Armor_Head_JawGuard` blows off; visor dims/shifts amber-red with glitch flicker; continuous blue electrical arc sparks; **Cockpit Glass Crack Lv 3**. |
| **`TorsoCore`** | Both chest plates & back cowl locked; cobalt turbine spins smoothly (`180°/s`). | `Armor_Torso_ChestLeft` detaches exposing titanium ribs; turbine spins fast (`420°/s`) shifting cyan $\rightarrow$ hot orange; faint white steam from rear vents. | `Armor_Torso_ChestRight` & `BackCowl` pop off exposing full spine & ribcage; core pulses fiery red-orange (`#FF3B14` HDR `4.8`, `720°/s`); heavy pressurized steam jets. |
| **`LeftArm`** | Full asymmetric hazard-stripe shield pauldron & gauntlet intact; bright chrome knuckles. | `Armor_LeftArm_ForearmCuff` & `BicepGuard` detach exposing hydraulic rods & copper elbow servo; scorch darkening on shield; intermittent oil spray. | Signature `Armor_LeftArm_ShieldPauldron` shatters off with heavy spark burst; exposed shoulder servo trails dark hydraulic mist + electrical sparks. |
| **`RightArm`** | Clean cobalt cap & gunmetal punching sleeve; smooth piston strike. | `Armor_RightArm_ForearmCuff` & `ElbowCap` detach; tricep chrome piston visibly smoking; metal scorch tint (`-25%` albedo). | `Armor_RightArm_Pauldron` blows off; exposed copper servo glows dull thermal red; heavy sparks on punch swing. |
| **`Legs`** | Full gunmetal thigh plates & cobalt hazard-stripe greaves; solid stance. | `Armor_Legs_ThighL`/`R` detach exposing dual quad pistons; pressurized hydraulic mist puffs from knee joints on each step. | `Armor_Legs_ShinL`/`R` detach exposing skeleton frame & calf thrusters; knees spark violently under load; limping procedural stance. |

---

## 4. MODEL 2 BLUEPRINT: `OBSIDIAN REX` ("HẮC VƯƠNG")
### Heavyweight League Champion Titan (Opponent / Swappable) / Đương Kim Vô Địch Hạng Nặng

### 4.1. Identity, Silhouette & Proportions / Bản Sắc & Tỷ Lệ Hình Khối
- **Archetype:** High-budget corporate League Champion engineered for intimidation and overwhelming kinetic knockout power. Clean, angular, faceted stealth-armor geometry contrasting sharply against Ironclad's bolted, patched scrapyard build.
- **Silhouette Hook (Instant Readability at 10m):** **Towering Broad-Shouldered Apex Predator** — `+17 cm` taller and `+20 cm` wider at the shoulders than Ironclad, crowned with an angular **horned crimson helmet crest**, massive **gold-anodized hydraulic shoulder rams**, and a glowing **furnace-amber chest reactor**.
- **Metric Proportions:**
  - **Total Height:** **`2.52 m`**
  - **Outer Shoulder Span:** **`1.36 m`** (symmetrical towering winged angular pauldrons)
  - **Chest Volume:** `0.86 m` wide × `0.66 m` deep × `0.70 m` tall (aggressive V-taper sternum)
  - **Fist Knuckle Block:** `0.28 m (W) × 0.25 m (H) × 0.32 m (L)` (oversized spiked impact rams)
  - **Footprint:** `0.30 m (W) × 0.50 m (L)` with armored heel hydraulic spurs
  - **Visual Weight Feel:** Imposing, dense, militarized pro-league juggernaut (~640 kg implied mass).

### 4.2. Three-Layer Anatomical Construction Breakdown / Cấu Tạo Chi Tiết 3 Lớp

1. **`Head` (Đầu Vương Miện Đỏ Thẫm & Mắt Kép):**
   - `Endo_`: Heavy gun-black machined alloy cranium core, triple neck hydraulic shock columns, armored braided spinal conduit, gold-plated optic circuit housing.
   - `Func_`: **Twin-Optic Crimson Lenses** (two aggressive angled predator-slit crimson optical sensors recessed beneath a sharp armored brow) + angular ventilated mandible grille.
   - `Armor_` *(2 detachable plates)*:
     - `Armor_Head_CrimsonCrest` *(Tier 1 detach @ 45% dmg)*: Sharp swept-back V-ridge royal crown crest in matte carbon-obsidian with metallic crimson edge trim.
     - `Armor_Head_FaceMask` *(Tier 2 detach @ 75% dmg)*: Angular stealth-faceted obsidian jaw & faceplate revealing the bare dark-steel skull beneath.

2. **`TorsoCore` (Thân Chữ V & Lò Phản Ứng Hổ Phách Hai Cửa Thoát):**
   - `Endo_`: Massive reinforced dark-alloy interlocking spine column (6 heavy vertebrae), heavy flared titanium ribcage framing an oversized **Dual-Vent Furnace-Amber Chest Reactor** (`ReactorTurbine`: high-torque 8-vane furnace turbine glowing deep incandescent amber inside twin angled thermal baffles).
   - `Func_`: Twin angled heat-exhaust manifolds flanking the upper trapezius + exposed gold-anodized waist torque pistons.
   - `Armor_` *(3 detachable plates)*:
     - `Armor_Torso_SternumV` *(Tier 1 detach)*: Central sharp V-shaped matte carbon-obsidian sternum plow with twin glowing amber louver vents.
     - `Armor_Torso_PecLeft` & `Armor_Torso_PecRight` *(Tier 2 detach)*: Layered faceted obsidian chest wings framed by brushed gold-anodized collar bevels.

3. **`LeftArm` & `RightArm` (Vai Thủy Lực Mạ Vàng & Nắm Đấm Đinh Tác Động):**
   - `Endo_`: Heavy dark-steel arm spars, oversized high-torque copper-wound shoulder & elbow servo cylinders, twin heavy-bore chrome & gold-anodized hydraulic rams driving the upper arm and forearm, armored black braided cables.
   - `Func_`: **Gold-Anodized Hydraulic Shoulder Rams** (exposed thick twin gold piston struts angled upward into the towering shoulder caps that recoil visibly during hooks/uppercuts) + **Brutal Spiked Hydraulic Impact Knuckles** (4 hardened pyramidal tungsten striking studs mounted across a hydraulic-driven anvil plate on each fist!).
   - `Armor_` *(3 detachable plates per arm)*:
     - `Armor_LeftArm_RamPauldron` / `Armor_RightArm_RamPauldron` *(Tier 2 detach)*: Massive angular swept carbon-obsidian shoulder armor shields with chamfered gold-anodized trim strips.
     - `Armor_LeftArm_CrusherGauntlet` / `Armor_RightArm_CrusherGauntlet` *(Tier 1 detach)*: Heavy angular beveled forearm crusher shield protecting the impact wrist.
     - `Armor_LeftArm_BicepShell` / `Armor_RightArm_BicepShell` *(Tier 1 detach)*: Faceted matte-black bicep armor cuff.

4. **`Legs` (Giáp Ống Quyển Hạng Nặng & Khớp Đẩy):**
   - `Endo_`: Heavy wide-stance pelvic hydraulic block, twin thick chrome thigh pistons per leg, oversized copper-wound knee actuator drums, heavy dual rear calf exhaust shock struts.
   - `Func_`: Heavy **Armored Greave Sabatons** with articulated rear hydraulic heel spurs for explosive heavyweight punch anchoring.
   - `Armor_` *(4 detachable plates — 2 per leg)*:
     - `Armor_Legs_ThighPlateL` / `Armor_Legs_ThighPlateR` *(Tier 1 detach)*: Broad angled carbon-obsidian thigh plates with thin gold chevron accents.
     - `Armor_Legs_HeavyGreaveL` / `Armor_Legs_HeavyGreaveR` *(Tier 2 detach)*: Thick angular wedge-shaped heavy armored greaves + pointed knee rams.

### 4.3. `OBSIDIAN REX` Exact Hex Color Palette & Unity URP Lit PBR Targets

| Material Slot Name | Surface Role | Base Color Hex | Metallic (`0–1`) | Smoothness (`0–1`) | Emission HDR Color & Intensity |
| :--- | :--- | :---: | :---: | :---: | :--- |
| `Mat_Obsidian_ArmorCarbon` | Primary matte angular carbon-obsidian outer armor | **`#17191E`** | `0.62` | `0.36` | None |
| `Mat_Obsidian_ArmorGraphite` | Secondary faceted gunmetal-graphite sub-plates | **`#2C313A`** | `0.80` | `0.48` | None |
| `Mat_Obsidian_GoldAnodized` | Hydraulic shoulder rams, collar trim, champion accents | **`#C9962B`** | `0.94` | `0.76` | None |
| `Mat_Obsidian_EndoDarkSteel` | Heavy internal dark-titanium endoskeleton | **`#49505B`** | `0.90` | `0.58` | None |
| `Mat_Obsidian_HydraulicChrome` | High-pressure actuator rods & tungsten knuckle spikes | **`#D4DCE4`** | `0.98` | `0.90` | None |
| `Mat_Obsidian_CopperCoil` | Exposed high-torque copper servo windings | **`#B85D2A`** | `0.92` | `0.62` | None |
| `Mat_Obsidian_OpticCrimson` | Twin-optic helmet lenses & crimson crest micro-LEDs | **`#FF1E2D`** | `0.10` | `0.92` | **`#FF1E2D` @ HDR `3.8`** *(flares `5.0` on Overdrive)* |
| `Mat_Obsidian_CoreAmber` | Dual-vent furnace-amber chest reactor & heat louvers | **`#FF7A14`** | `0.15` | `0.85` | **`#FF7A14` @ HDR `3.6`** *(shifts white-hot `#FFB347` @ `5.5` on Overheat)* |

### 4.4. `OBSIDIAN REX` — 3 Visual Damage States Per Limb (`ApplyPartVisualDamage`)

| `BodyPartId` | **State 0: Optimal (`0%–34%` dmg)** | **State 1: Damaged (`35%–69%` dmg)** | **State 2: Exposed/Critical (`70%–100%` dmg)** |
| :--- | :--- | :--- | :--- |
| **`Head`** | Full royal crimson crest & stealth face mask; razor-sharp twin crimson optics (`#FF1E2D`). | `Armor_Head_CrimsonCrest` snaps off; left optic flickers irregularly; scorch slashes across obsidian faceplate; **Cockpit Glass Crack Lv 1–2**. | `Armor_Head_FaceMask` blows off revealing dark-alloy robotic skull; one optic dies completely while the other strobes red sparks; **Cockpit Glass Crack Lv 3**. |
| **`TorsoCore`** | Intact V-sternum & obsidian chest wings; steady pulsing furnace-amber glow behind louvers. | `Armor_Torso_SternumV` detaches exposing the dual-vent furnace turbine spinning fast; glowing amber heat haze & intermittent embers venting. | Both `Armor_Torso_PecLeft`/`Right` blow away; full flared titanium ribcage & blazing furnace core (`HDR 5.5`) erupting continuous steam & ember jets. |
| **`LeftArm` / `RightArm`** | Pristine matte-obsidian pauldrons, gleaming gold hydraulic shoulder rams, intact spiked gauntlets. | `CrusherGauntlet` & `BicepShell` detach exposing chrome pistons & copper elbow drum; gold shoulder ram scorched and leaking dark hydraulic mist. | Massive `RamPauldron` blasts off with intense spark shower; exposed shoulder ram vents smoke; spiked knuckles spark erratically. |
| **`Legs`** | Towering angular obsidian greaves & gold-accented thigh plates; commanding grounded posture. | `Armor_Legs_ThighPlateL`/`R` pop off exposing quad hydraulic cylinders; mist jets hiss from knees on heavy pivot steps. | `Armor_Legs_HeavyGreaveL`/`R` shatter off exposing heavy dark-steel shin framework & calf thrusters; knees throw continuous metallic grind sparks. |

---

## 5. ARENA ARCHITECTURE, LIGHTING & VFX ART DIRECTION / MỸ THUẬT VÕ ĐÀI, ÁNH SÁNG & HIỆU ỨNG

### 5.1. Visual Atmosphere / Không Khí Điện Ảnh ("Gritty Industrial Steel Arena")
To make dark metallic robots (`#17191E` Obsidian and `#3A4048` Gunmetal) read with razor-sharp AAA clarity rather than turning into muddy black silhouettes, the scene `SteelbondArena.unity` MUST combine **dark industrial environments** with **high-contrast warm/cool directional rim lighting** and **wet specular floor reflections**.

### 5.2. URP Post-Processing & Quality Baseline (Synced with `ArenaPostProcessProfile.asset`)
- **Render Pipeline:** Unity 6 URP Desktop High — `HDR: Enabled`, `MSAA: 4x`, `Soft Shadows: High`, `Shadow Cascades: 4` (max shadow distance `35m` tight around ring for razor-sharp robot self-shadowing), `SSAO: Enabled` (radius `0.45`, intensity `1.2` to ground every bolt, piston, and ribcage crevice!).
- **Global Volume Stack:**
  - **Tonemapping:** `ACES Filmic` (prevents bright sparks & HDR cores from clipping to flat white).
  - **Bloom:** `Threshold = 0.95`, `Intensity = 0.45`, `Scatter = 0.65` (only HDR emissives >1.0—visors, plasma/furnace cores, metal impact sparks—trigger crisp cinematic bloom).
  - **Color Adjustments:** `Post Exposure = +0.15`, `Contrast = +12`, `Color Filter = #F6F9FF` (subtle steel cool shadow bias).
  - **Vignette:** `Intensity = 0.28`, `Smoothness = 0.42` (frames combat focus cleanly).
  - **Chromatic Aberration:** Base `0.00`, dynamically pulsed to `0.35–0.65` for `0.25s` on heavy Head hits, Armor Detach, and Slow-Mo Knockdown Replays!

### 5.3. Three-Point Dramatic Industrial Lighting Rig
1. **Overhead Arena Key Cluster (Warm Sodium/Tungsten Spotlights):**
   - Mounted inside the overhead steel I-beam truss cage at `Y = 6.2 m`, aimed directly at ring center `(0, 0.95, 0)`.
   - Color: **`#FFD29D`** (~3800K warm industrial key), Spot Angle `52°`, Inner Angle `26°`, Shadow Casting `Soft`.
   - Paired with translucent additive Fresnel **Volumetric Light Cone Meshes** (`alpha ~0.07`) descending through faint industrial dust haze.
2. **Cool Cyan Rim / Edge-Carving Backlights (Signature Separation):**
   - Two opposite high-angle truss spotlights positioned at `(-5.5, 5.2, -5.5)` and `(5.5, 5.2, 5.5)` aimed across the fighters' shoulders.
   - Color: **`#38D9FF`** (crisp cyan steel rim), Intensity moderate-high, no hard shadows needed (saves GPU) — creates unmistakable glowing metallic highlights along `Obsidian Rex`'s black carbon bevels and `Ironclad`'s bolted shoulders!
3. **Warm Amber Under-Ring & Corner Accent Lights:**
   - Low-mounted corner cage uplights at `Y = 1.4 m` outside the 4 posts.
   - Color: **`#FF8C24`** (molten foundry amber) — illuminates wet steel diamond-plate reflections, rising hydraulic steam, and under-arm mechanical details.
4. **Ambient & Fog:**
   - `RenderSettings.ambientMode = Trilight`: Sky `#1C2533`, Equator `#12171F`, Ground `#0A0C10`.
   - Subtle Exponential Squared Fog (`#0B0F15`, density `0.018`) to drop the outer warehouse/stadium walls into moody atmospheric depth while keeping the 8m ring crystal clear.

### 5.4. Arena Geometry & Hazard Visual Modes (`ArenaHazardMode`)
- **Ring Dimensions:** **`8.0 m × 8.0 m`** elevated fighting deck (`Deck Surface Y = 0.00 m` for clean robot root grounding, pit surround recessed at `Y = -0.95 m`).
- **Structural Props:**
  - Heavy welded diamond-plate steel deck panels (`Base #2A2E35`, Metallic `0.78`, Smoothness `0.48` in `Dry`) with painted weathered fighting boundary octagon (`#C88E1A`) and central STEELBOND geometric stencil emblem.
  - 4 heavy reinforced steel corner posts (`Height 2.2 m`, black/yellow hazard collars) anchoring 3 tensioned braided-steel ring cables (`Y = 0.65m`, `1.20m`, `1.75m`).
  - Overhead bolted industrial steel truss cage (`10m × 10m` frame at `Y = 6.2m`) holding industrial floodlight cages, corner scoreboards, and hanging chain accents.
- **Dynamic Hazard Look-Dev (`ArenaHazardMode`):**
  1. **`Dry` (Standard League Deck):** Brushed scuffed steel (`Smoothness 0.48`), faint dust motes drifting through overhead light beams, crisp warm/cool floor contrast.
  2. **`OilSlick` (Underground Oil Hazard):** Dark glossy oil puddle decals & wet deck shader boost (`Smoothness 0.94`, subtle oil-slick dark petrol tint `#111824`) catching bright mirror-like amber & cyan streaks from the overhead trusses; dark viscous oil droplet splashes emitted from robot feet during fast movement/slips.
  3. **`Rain` (Underground Open-Roof Storm):** Entire ring deck turns rain-slick (`Smoothness 0.86`, subtle darkened albedo); directional angled streak rain particle curtains illuminated by the volumetric spotlights; micro-splash ripples on robot shoulders & floor; **Blue-White Electric Arc Crackles (`#66F0FF`, HDR `4.5`)** snapping violently when exposed endoskeleton limbs take damage!

### 5.5. Combat VFX & Impact Feedback Spec
- **Armor & Metal Impact Sparks:** High-velocity streaky billboard particles (`#FFF2C2` core $\rightarrow$ `#FF6B1A` tail, HDR Emission `4.2`), world-space gravity + ring floor bounce (`dampen 0.55`, `bounce 0.45`). Scale burst count by impact energy (`15` sparks on Jab $\rightarrow$ `65+` sparks + shockwave ring on Overdrive / Armor Detach!).
- **Armor Plate Detachment:** Detaching `ArmorPlateEntry` spawns a bright white-orange weld-shear flash at the bolt point, launches the plate outward along `impactForce` with spin torque and trailing smoke wisp for `1.5s`, then settles physically onto the ring deck.
- **Hydraulic Mist & Core Overheat Steam:** Soft alpha-blended expanding vapor plumes (`#B8C8D4` translucent mist for hydraulic oil leaks; dense bright backlit `#FFE0C2` / `#D8E4EE` turbulent jets for core vents).
- **1st-Person Cockpit Visor HUD & Glass Fracture:** Screen-space curved visor frame + procedural crack overlay shader (`CrackStage 0/1/2/3` driven directly by `Head` durability) + subtle cyan/amber diegetic limb silhouette readout in bottom corners + electromagnetic glitch flicker for `0.3s` upon taking head trauma.
