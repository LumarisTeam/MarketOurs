## 打包与发布（Downloader 发行）

统一发布入口为 `app/mobile_app/scripts/release.sh`。脚本会先执行 `flutter clean` 和 `flutter pub get`，再把产物复制到 `dist/`（可用 `--skip-clean` 跳过清理）。通过 `.build/release.lock` 防止同一项目的并发构建冲突。

```bash
# 查看帮助
app/mobile_app/scripts/release.sh --help

# 构建单个平台，或构建当前主机支持的全部平台
app/mobile_app/scripts/release.sh build android-apk
app/mobile_app/scripts/release.sh build android-aab --channel appstore
app/mobile_app/scripts/release.sh build all --output-dir ./dist
```

支持的目标：`android-apk`、`android-aab`、`ios`、`macos`、`windows`、`linux`、`web`、`all`。

### 构建渠道（`UPDATE_CHANNEL`）与客户端更新检查

Android 端已接入 Downloader 应用内更新检查（启动自动检查 + 「我的 → 关于 → 应用版本」手动检查），并按设备 ABI（`arm64-v8a` / `armeabi-v7a` / `x86_64` / `x86`）自动匹配对应的 APK 下载链接：

- `UPDATE_CHANNEL=downloader`（默认）：启用 Downloader 更新检查
- `UPDATE_CHANNEL=appstore`：关闭应用内更新检查（适用于应用商店包）
- 也可通过 `--dart-define=DOWNLOADER_API_URL=...`、`DOWNLOADER_APP_ID=...`、`DOWNLOADER_ANDROID_CHANNEL_ID=...` 覆盖默认配置（默认指向 `https://appapi.xauat.site`，光汇 App ID `67079a44-dbef-4c8d-b2b5-998ff509004a`，Android 渠道 ID `9e1a198a-a0c2-4017-b492-f2d0e5bee437`）。
- 在发布说明中包含 `[强制更新]` 时，客户端会忽略用户先前的「忽略此版本」记录并弹出强制更新提示。

### 上传到 Downloader 平台

使用发布权限 API Key（请求头 `X-API-Key`）调用 `POST /api/Release` 与 `POST /api/Soft/upload`。默认只上传 Android APK（`*.apk`），AAB 仅发 Google Play，Apple 产物走 App Store Connect：

| 环境变量 | 说明 |
| --- | --- |
| `RELEASE_SERVER_API` | Downloader 后端 API 根地址，如 `https://appapi.xauat.site`（不要带 `/api`，默认 `http://localhost:5046`） |
| `RELEASE_SERVER_API_KEY` | 发布用 API Key（`dlk_` 开头），在 Downloader 管理后台创建 |
| `RELEASE_APP_ID` | 应用 ID（光汇：`67079a44-dbef-4c8d-b2b5-998ff509004a`） |
| `RELEASE_CHANNEL_ID` | 渠道 ID（Android：`9e1a198a-a0c2-4017-b492-f2d0e5bee437`） |
| `RELEASE_ID` | 展示给用户的版本号，默认取 `pubspec.yaml` 的 version |
| `RELEASE_NAME` | Release 名称，默认与 `RELEASE_ID` 相同 |
| `RELEASE_DESCRIPTION` | 更新说明（可选） |
| `RELEASE_UPLOAD_NAME_PREFIX` | 上传文件名称前缀，默认 `Downloader` |
| `RELEASE_UPLOAD_PATTERNS` | 上传文件匹配模式（空格分隔），默认 `*.apk` |

```bash
RELEASE_SERVER_API='https://appapi.xauat.site' \
RELEASE_SERVER_API_KEY='dlk_...' \
RELEASE_APP_ID='67079a44-dbef-4c8d-b2b5-998ff509004a' \
RELEASE_CHANNEL_ID='9e1a198a-a0c2-4017-b492-f2d0e5bee437' \
  app/mobile_app/scripts/release.sh release android-apk --output-dir ./dist
```

### 推 Tag 自动发布（GitHub Actions）

推送 tag（如 `1.0.1` 或 `v1.0.1`）会触发 `.github/workflows/release.yml`：

1. `prepare`：解析 tag 与附注说明，并校验版本号与 `app/mobile_app/pubspec.yaml` 一致；
2. `build-android` / `build-linux`：并行构建 Android（split-per-abi APK + AAB）与 Linux（x64 tar.gz）；
3. `publish`：**先上传 APK 到 Downloader**，成功后再创建 GitHub Release，避免出现「GitHub 已发布但 App 内查不到更新」的不一致状态。

```bash
git tag -a v1.0.1 -m '修复若干已知问题'
git push origin v1.0.1
```

需要在仓库 `Settings → Secrets and variables → Actions` 配置以下 Secrets：

| Secret | 必填 | 说明 |
| --- | --- | --- |
| `RELEASE_SERVER_API` | 是 | Downloader 后端 API 根地址，如 `https://appapi.xauat.site` |
| `RELEASE_SERVER_API_KEY` | 是 | Downloader 发布用 API Key（`dlk_` 开头） |
| `RELEASE_APP_ID` | 是 | 光汇应用 ID（`67079a44-dbef-4c8d-b2b5-998ff509004a`） |
| `RELEASE_CHANNEL_ID` | 是 | Android 渠道 ID（`9e1a198a-a0c2-4017-b492-f2d0e5bee437`） |
| `ANDROID_KEYSTORE_BASE64` | 是 | `android/keys/upload-keystore.jks` 的单行 base64 |
| `ANDROID_KEYSTORE_PASSWORD` | 是 | 密钥库密码（`storePassword`） |
| `ANDROID_KEY_ALIAS` | 是 | 密钥别名（`keyAlias`） |
| `ANDROID_KEY_PASSWORD` | 是 | 密钥密码（`keyPassword`） |
| `JPUSH_APPKEY` / `JPUSH_CHANNEL` 等 | 否 | 极光与厂商推送通道参数（未配置时自动跳过） |
| `ANDROID_GOOGLE_SERVICES_JSON_BASE64` / `ANDROID_AGCONNECT_SERVICES_JSON_BASE64` | 否 | FCM / 华为配置文件 base64（未配置时自动跳过） |

生成 keystore base64：

```bash
base64 -i app/mobile_app/android/keys/upload-keystore.jks | tr -d '\n' | pbcopy
```

### Apple 平台本地构建与上传（iOS / macOS）

Apple 签名依赖本机钥匙串证书与 Xcode 账号，使用 `app/mobile_app/scripts/release-apple.sh` 在 macOS 上构建并可选上传至 App Store Connect（不经过 Downloader）：

```bash
# 仅构建（使用 --channel appstore）
app/mobile_app/scripts/release-apple.sh ios

# 构建并上传到 App Store Connect（上传前会自动调用 verify_asc_key.sh 预检）
ASC_API_KEY_ID='ABC1234567' \
ASC_ISSUER_ID='YOUR_ISSUER_UUID' \
  app/mobile_app/scripts/release-apple.sh ios --upload
```

### Android 极光推送配置

系统通知已接入 Android + JPush。要让真机收到远程推送，还需要补齐以下本地配置：

1. 在极光控制台创建 Android 应用，包名填写 `com.luckyfish.lumalis`
2. 推荐在本地私有文件 `app/mobile_app/android/local.properties` 中提供：

   ```bash
   JPUSH_APPKEY=你的极光 AppKey
   JPUSH_CHANNEL=developer-default
   ```

   如果要启用厂商通道，也可以继续在同一个文件里补：

   ```bash
   # FCM
   ENABLE_FCM=true

   # Xiaomi
   ENABLE_XIAOMI=true
   XIAOMI_APPID=你的小米 AppID
   XIAOMI_APPKEY=你的小米 AppKey

   # Vivo
   ENABLE_VIVO=true
   VIVO_APPID=你的 Vivo AppID
   VIVO_APPKEY=你的 Vivo AppKey

   # Oppo / OnePlus / realme
   ENABLE_OPPO=true
   OPPO_APPID=你的 Oppo AppID
   OPPO_APPKEY=你的 Oppo AppKey
   OPPO_APPSECRET=你的 Oppo AppSecret

   # Huawei
   ENABLE_HUAWEI=true

   # Honor
   ENABLE_HONOR=true
   HONOR_APPID=你的 Honor AppID
   ```

   `local.properties` 已被 Git 忽略，不会提交到仓库。

   也支持放在 `gradle.properties` 或环境变量中：

   ```bash
   JPUSH_APPKEY=你的极光 AppKey
   JPUSH_CHANNEL=developer-default
   ```

3. 如果启用 FCM，还需要把 Firebase 控制台下载的
   `google-services.json`
   放到：

   `app/mobile_app/android/app/google-services.json`

4. 如果启用 Huawei，还需要把华为后台下载的
   `agconnect-services.json`
   放到：

   `app/mobile_app/android/app/agconnect-services.json`

5. 重新执行：

   ```bash
   flutter pub get
   flutter analyze
   flutter run
   ```

说明：
- 如果没有配置 `JPUSH_APPKEY`，应用仍可正常启动，只是会自动跳过推送初始化。
- 如果没有配置对应厂商的 AppId / AppKey，相关厂商通道会自动保持关闭，不影响其他通道。
- `OPPO_APPID`、`OPPO_APPKEY`、`OPPO_APPSECRET` 支持直接写后台原值；构建脚本会自动补 `OP-` 前缀。
- 登录后会自动注册极光 `registrationId`；登出时会自动向后端清空该 token。
- 华为 / 荣耀 / 小米 / vivo / oppo 通道都通过极光 Android 插件自动接入，无需手动添加原生 receiver/service。

#### 厂商通道备注

- Huawei：需要 `agconnect-services.json`，并且调试包/正式包签名证书指纹要和华为开发者后台配置一致。
- Honor：需要在荣耀开发者后台配置应用签名 SHA256，单有 `HONOR_APPID` 还不够。
- Xiaomi：建议在小米开放平台中确认应用包名仍然是 `com.luckyfish.lumalis`。
- Vivo：推送测试通常还需要在 vivo 开发平台完成应用审核或测试设备绑定。
- Oppo：支持范围通常覆盖 OPPO / OnePlus / realme；平台参数经常要求使用正式应用包名。
