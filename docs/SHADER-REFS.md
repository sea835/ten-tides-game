# Kiểm kê Shader.Find trong Assets/Scripts (B-PERF-2)

Đo lần đầu: worktree `oc/net`. Hoàn tất: worktree `oc/hygiene`, Unity 6000.3.30f1. Số liệu: `grep -rn "Shader.Find" apps/unity/Assets/Scripts`.

## Số liệu

- Bản đo đầu: 50 dòng `Shader.Find`, 6 dòng ở `Assets/Scripts/Editor/` (chỉ Editor), 44 chỗ chạy trong bản build. Đã sửa 9 chỗ (đợt `oc/net`).
- Đợt `oc/hygiene` (B-PERF-2): **41 chỗ còn lại đã chuyển hết** sang `ShaderLibrary`. Giữa hai lần đo mã thêm 3 chỗ mới
  (`Comms/ZoneWallView.cs` 2 dòng, bản sao `StreakModelKit.cs` ở Air và Destruction), nên bảng dưới liệt kê theo tệp thay vì theo số dòng cũ.
- Sau đợt này: `grep -rn "Shader.Find" apps/unity/Assets/Scripts` chỉ còn `Settings/ShaderLibrary.cs` (lối dự phòng có cảnh báo, và `ShaderLibrarySetup`
  trong Editor) cùng các tệp trong `Editor/`. Test `HygieneTests.RuntimeScripts_HaveNoDirectShaderFindOrStandardFallback` giữ nguyên trạng này
  (cấm `Shader.Find(` và chuỗi `"Standard"` đi kèm shader ngoài `ShaderLibrary.cs` và `Editor/`).
- Không còn dự phòng `Standard` ở đâu trong mã chạy. Chuỗi dự phòng mới: Unlit → Unlit/Color → Lit; Particles/Unlit → Unlit.

## Cách dùng `ShaderLibrary`

- `ShaderLibrary.ResolveLit()`, `ResolveUnlit()`, `ResolveParticlesUnlit()`, `ResolveOceanWater()`: shader hay dùng.
- `ShaderLibrary.Find(tên)`: thay trực tiếp `Shader.Find(tên)` cho shader còn lại (TerrainLit, SnowLit, LightningBolt, Sky, Skybox/Procedural,
  Vegetation/Instanced, Decal). Thư viện giữ chúng trong trường `extraShaders` (danh sách ở `ShaderLibrary.ExtraNames`).
- Thêm shader mới: thêm tên vào `ExtraNames`, chạy `unity_exec.sh <worktree> TenTides.Settings.ShaderLibrarySetup.Install`
  (ghi lại `Assets/Settings/ShaderLibrary.asset`, đã nằm trong Preloaded Assets). Thiếu trong thư viện thì `Find` ghi `LogWarning` rồi mới tra theo tên.
- `HygieneTests.ShaderLibraryAsset_HoldsEveryRuntimeShader` kiểm asset có đủ shader trong danh sách.

## Cơ chế rủi ro

- `Shader.Find` chỉ thấy shader có trong bản build. Always Included (`ProjectSettings/GraphicsSettings.asset`) chỉ có 7 shader
  built-in và 1 shader tự tạo, không có URP Lit/Unlit.
- Shader URP được giữ trong build khi có vật liệu/prefab/scene tham chiếu serialize tới nó. Đo trong `Assets`:
  - URP Lit (GUID 933532a4…): 62 tệp `.mat/.prefab/.unity/.asset` tham chiếu → gần như chắc chắn có trong build.
  - URP Unlit (GUID 650dd952…): 3 tệp.
  - `TenTides/Naval/OceanWater`: 1 vật liệu. `TenTides/Terrain/SnowLit`, `TenTides/LightningBolt`: 1 mỗi cái. `TenTides/Sky`: 2.
  - `Standard` (fileID 46) và `Unlit/Color` (fileID 10755): 0 tệp tham chiếu. Dự phòng "Standard" không chạy trên URP → vật thể hồng.
- Tên chuỗi trong `Shader.Find` không đảm bảo shader có trong bản build. Đó là lý do cần tham chiếu serialize.

## Bảng theo tệp (41 chỗ chạy trong bản build, đều ✅)

Rủi ro "hồng" cũ cho từng nhóm xem mục "Cơ chế rủi ro". Cột cuối là hàm thay thế.

| Tệp (dòng cũ) | Shader trước | Thay bằng |
|---|---|---|
| Settings/DecalPool.cs:65 | Shader Graphs/Decal | `ShaderLibrary.Find(DecalShaderName)` |
| Weapons/WeaponViewModel.cs:801, 895 | URP/Lit | `ResolveLit()` |
| Weapons/WeaponViewModel.cs:814 | URP/Unlit | `ResolveUnlit()` |
| Weapons/WeaponFxPool.cs:995–997 | URP/Unlit, Particles/Unlit, Lit | `ResolveUnlit()`, `ResolveParticlesUnlit()`, `ResolveLit()` |
| Air/AirFxPool.cs:789–791 | Unlit → Unlit/Color → **Standard**; Particles/Unlit; Lit | `ResolveUnlit()`, `ResolveParticlesUnlit()`, `ResolveLit()` |
| Air/Models/StreakModelKit.cs:507–508 (mới) | Lit → **Standard**; Unlit → Unlit/Color | `ResolveLit()`, `ResolveUnlit()` |
| Destruction/Models/StreakModelKit.cs:507–508 (mới) | như trên | như trên |
| Atmosphere/AtmosphereController.cs:128, 129, 139 | SnowLit, LightningBolt, Sky → Skybox/Procedural | `Find(SnowLitName / LightningBoltName / SkyName)`, dự phòng `Find(SkyboxProceduralName)` |
| Atmosphere/AtmosphereWeather.cs:84, 101 | Particles/Unlit → Particles/Unlit (legacy) | `ResolveParticlesUnlit()` |
| Atmosphere/AtmosphereWeather.cs:120 | LightningBolt → Particles/Unlit | `Find(LightningBoltName) ?? ResolveParticlesUnlit()` |
| Map/MapLoader.cs:279 | TenTides/Vegetation/Instanced | `Find(MapVegetation.ShaderName)` |
| Map/MapLoader.cs:455 | URP/Terrain/Lit | `Find(TerrainLitName)` |
| Map/MapLoader.cs:499, 592, 884 | URP/Lit (`options.BoxShader` ưu tiên) | `ResolveLit()` |
| Terrain/TerrainTexturer.cs:187 | URP/Terrain/Lit | `Find(TerrainLitShader)` |
| Naval/NavalFxPool.cs:879–880 | Unlit → Unlit/Color → **Standard**; Lit → **Standard** | `ResolveUnlit()`, `ResolveLit()` |
| Destruction/DestructionUtils.cs:155–156 | Unlit → Lit → **Standard**; Lit → **Standard** | `ResolveUnlit()`, `ResolveLit()` |
| Vehicles/VehicleModelBuilder.cs:591–592 | Lit → **Standard**; Unlit → Unlit/Color → Lit | `ResolveLit()`, `ResolveUnlit()` |
| Vehicles/VehicleFxPool.cs:967–969 | Unlit → Unlit/Color → **Standard**; Particles/Unlit; Lit | `ResolveUnlit()`, `ResolveParticlesUnlit()`, `ResolveLit()` |
| Gadgets/DeployableModelBuilder.cs:310–311 | Lit → **Standard**; Unlit → Sprites/Default → Lit | `ResolveLit()`, `ResolveUnlit()` |
| Gadgets/GadgetFxPool.cs:477–478 | Unlit → Sprites/Default → **Standard**; Particles/Unlit | `ResolveUnlit()`, `ResolveParticlesUnlit()` |
| Comms/ZoneWallView.cs:195–196 (mới) | `Resources.Load` rồi Shader.Find ZoneWall/ZoneLine | `Resources.Load ?? ShaderLibrary.Find(...)` (hai shader nằm trong `Resources/`, luôn có trong build) |

Đã sửa ở đợt `oc/net` (giữ nguyên): Air/AirModelBuilder.cs:601–602, Map/BuildingDetails.cs:116, Naval/NavalModelBuilder.cs:1098–1099,
Naval/NavalOcean.cs:200/203, Naval/NavalWorld.cs:739–740.

Còn lại ở Editor, không vào bản build (6 dòng, giữ `Shader.Find`): Weapons/Editor/GunMaterialBuilder.cs:123, 159; Editor/MapImporter.cs:449, 561, 775, 1129.

## Cần kiểm khi có bản build

- Bản build IL2CPP: 0 vật liệu hồng ở 9 map, tia sét/tuyết/trời (TenTides/Sky) hiện đúng, decal lỗ đạn hiện (Shader Graphs/Decal giờ được
  tham chiếu qua thư viện nên được đưa vào build).
- Asmdef `TenTides.AtmosphereView` và `TenTides.TerrainView` đã thêm tham chiếu `TenTides.Settings` để gọi `ShaderLibrary`.
