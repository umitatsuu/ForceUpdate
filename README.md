# Force Update

Chặn các bản cài cũ: khi **version code** đang cài thấp hơn mức tối thiểu trên remote config, game hiện popup bắt cập nhật và dẫn người chơi sang store. Không phải sửa dòng code nào của game.

Yêu cầu: uGUI và TextMeshPro, đã import **TMP Essential Resources** (Window > TextMeshPro > Import TMP Essential Resources): font của popup dùng shader của TMP, thiếu thì chữ không hiện và gói sẽ cảnh báo trong Console. Phát triển và test trên Unity 2022.3, Android. Firebase Remote Config và Google Play In-App Update là tuỳ chọn.

## Cài đặt

Chọn **một** trong hai cách. Đừng cài cả hai trong cùng project (trùng assembly).

### Cách 1: Package Manager (Git URL)

**Window > Package Manager > + > Add package from git URL...** rồi dán:

```
https://github.com/Blackgemsglobal/ForceUpdate.git
```

Hoặc thêm vào `Packages/manifest.json`:

```json
"com.blackgems.forceupdate": "https://github.com/Blackgemsglobal/ForceUpdate.git#v1.0.0"
```

- Thêm `#v1.0.0` (tag) để ghim phiên bản; bỏ đi thì lấy bản mới nhất của nhánh `main`. Cập nhật: đổi tag, hoặc bấm **Update** trong Package Manager.
- Máy phải có Git và có quyền đọc repo.
- Gói nằm ở `Packages/com.blackgems.forceupdate` và ở chế độ chỉ đọc.

### Cách 2: Offline (.unitypackage)

Tải [`Offline~/ForceUpdate.unitypackage`](Offline~/ForceUpdate.unitypackage) rồi **Assets > Import Package > Custom Package...**. Gói nằm ở `Assets/ForceUpdate`.

### Sau khi cài (cả hai cách)

Lần đầu, gói tự làm 3 việc và ghi log `[ForceUpdate] First-time setup done`:

- tạo `Assets/ForceUpdate/Resources/ForceUpdateSettings.asset` (cấu hình riêng của từng project, luôn nằm trong `Assets`);
- thêm `ForceUpdateScene` vào **cuối** Build Settings (scene khởi động của game không đổi);
- bật scripting define cho SDK có trong project: `FORCE_UPDATE_FIREBASE`, `FORCE_UPDATE_PLAY_APPUPDATE`.

Sau đó tạo key trên Firebase Remote Config (mặc định `force_update`) với JSON bên dưới.

Xong. Gói tự chạy khi mở app. Có thể làm lại từng bước ở menu **Tools > Force Update**.

## JSON trên remote config

```json
{
  "min_version_code": 5,
  "min_version_code_android": 5,
  "min_version_code_ios": 12,
  "title": "Update required",
  "message": "A new version is available. Please update to keep playing.",
  "button": "Update",
  "store_url_android": "",
  "store_url_ios": "",
  "enabled": true
}
```

- Mọi trường đều không bắt buộc. Chỉ cần `{"min_version_code": 5}`, hoặc thậm chí chỉ số `5`.
- `min_version_code_android` / `min_version_code_ios` (nếu > 0) được ưu tiên hơn `min_version_code`.
- Bản đang cài có version code **nhỏ hơn** mức tối thiểu thì bị chặn. Bằng hoặc lớn hơn thì vào game.
- `title`, `message`, `button` trống thì dùng chữ mặc định trong Settings. Popup chỉ hỗ trợ **tiếng Anh**: nó dùng font riêng của gói (`Fonts/ForceUpdateFont SDF`, bake từ Liberation Sans, không liên quan font của game) chỉ gồm ký tự ASCII và dấu câu thông dụng.
- `store_url_android` trống thì mở `market://details?id=<package id>`, không mở được thì mở trang web Play Store. iOS dùng `store_url_ios`, trống thì dùng **iOS Store Url** trong Settings.
- `"enabled": false` tắt chặn mà không cần xoá key.

**Luôn cho vào game** khi: không có key, JSON sai, mất mạng, Firebase lỗi, hoặc quá thời gian chờ (`Fetch Timeout Seconds`, mặc định 10 giây). Nếu kết quả về trễ sau thời gian chờ mà bản cài đã cũ thì vẫn chặn.

## Cách hoạt động

- Version code đọc qua `PackageManager.getPackageInfo` trên Android (`getLongVersionCode` từ API 28), `CFBundleVersion` trên iOS, `PlayerSettings` trong Editor.
- Khi phải cập nhật, `ForceUpdateScene` được load **additive** nên không object nào của game bị huỷ giữa chừng. Popup tự giữ lại qua các lần game chuyển scene, phủ kín màn hình, không có nút đóng, không phản ứng với nút Back. Quay lại từ store vẫn bị chặn.
- `Pause Game While Blocked` (mặc định bật): đặt `Time.timeScale = 0` và tắt tiếng khi popup đang hiện.
- Nếu bật `Try Play In App Update` và project có `com.google.play.appupdate`, gói thử luồng cập nhật IMMEDIATE của Google Play trước; người chơi huỷ thì popup vẫn ở đó.

### Không đụng tới Remote Config của game

Phần đọc Firebase nằm trong asmdef riêng (`Integrations/Firebase`) và:

- **không** tự khởi tạo Firebase: chờ đến khi game tạo xong `FirebaseApp` mặc định rồi mới chạy (`Wait For Game Firebase Init`);
- đọc qua một `FirebaseApp` **đặt tên riêng** (`force_update`), có cache, fetch và activate riêng;
- không gọi `SetDefaults`, `SetConfigSettings`, `Fetch` hay `Activate` trên instance mặc định của game.

Lưu ý: instance riêng có installation ID riêng, nên đừng target key `force_update` theo Analytics audience hoặc A/B test. Điều kiện theo phiên bản app, nền tảng, quốc gia vẫn dùng được. Mỗi lần mở app tốn thêm một request fetch.

Muốn dùng chung dữ liệu game đã fetch: đổi `Firebase Read Mode` sang `DefaultInstanceReadOnly` (chỉ đọc giá trị, không fetch).

## Tự nối vào luồng khởi động (không bắt buộc)

Mặc định không cần làm gì. Nếu muốn game tự quyết định thời điểm kiểm tra, tắt `Auto Check On Startup` rồi gọi:

```csharp
using ForceUpdateKit;

ForceUpdateChecker.Check(state =>
{
    if (state == ForceUpdateState.UpdateRequired) return; // popup đã hiện, dừng luồng vào game
    LoadNextScene();
});

// hoặc trong coroutine
yield return ForceUpdateChecker.WaitForCheck();
```

Dùng nguồn config khác thay cho Firebase (gán trong `Awake` hoặc `Start` của scene đầu tiên):

```csharp
ForceUpdateChecker.ConfigSource = new DelegateConfigSource(() => MyRemoteConfig.GetString("force_update"));
```

`ForceUpdateChecker.StateChanged` báo kết quả để ghi analytics.

## Test trong Editor

**Tools > Force Update > Test In Editor**:

- **Real Config**: chạy như trên máy thật.
- **Force Outdated**: luôn coi bản đang cài là cũ.
- **Override JSON**: dùng `Editor Override Json` trong Settings (để trống = thiếu config).

Các chế độ test chỉ có tác dụng trong Editor, không ảnh hưởng bản build.

## Menu

| Menu | Việc làm |
| --- | --- |
| Settings | Mở asset cấu hình (key, thời gian chờ, chữ mặc định, URL iOS...) |
| Add Scene To Build Settings | Thêm `ForceUpdateScene` nếu thiếu |
| Sync Integration Defines | Bật/tắt define theo SDK có trong project |
| Advanced > Rebuild Popup Prefab And Scene | Dựng lại prefab, scene và sprite từ code (font có sẵn được giữ nguyên). Không dùng được khi cài bằng Git URL |
| Advanced > Export Package | Xuất `Builds/ForceUpdate.unitypackage` (không kèm asset Settings). Chỉ có khi gói nằm trong `Assets` |

Khi build, gói cảnh báo nếu scene chưa có trong Build Settings, thiếu define Firebase hoặc thiếu shader TMP.
