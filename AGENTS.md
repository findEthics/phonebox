# PhoneBox — Agent Instructions

## Fork Decisions (`findEthics/phonebox`)

- **Auto-updates disabled by default**: `UpdateConfig.Auto` defaults to `false` (`agent/PhoneBox.Agent/Config.cs`, `agent/PhoneBox.Agent/settings.html`). Do not re-enable automatic upstream updates.
- **Update repository**: `updates.repo` defaults to `findEthics/phonebox` (not upstream `ersinkoc/phonebox`) in `Config.cs` (default + blank-value normalization) and `settings.html`.

## Architecture & Component Boundaries

- **Components**:
  - `agent/PhoneBox.Agent` — .NET 10 C# ASP.NET Core desktop agent (`Program.cs`, `Config.cs`). Multi-targets `net10.0` (Linux/macOS) and `net10.0-windows10.0.19041.0` (Windows WinForms/NAudio).
  - `android/` — Single Gradle module (`:app`), Kotlin 2.0.21, `minSdk = 21`, `compileSdk = 35` / `targetSdk = 35`. Launcher `MainActivity.kt` hosts a WebView + native bridge; `AgentLink.kt` owns transport and pairing.
  - `ios/PhoneBox/` — Swift app (`PhoneBoxApp.swift`) + local SwiftPM package `PhoneBoxKit` (portable parsing, proxy policy, handshake/failover logic). Project file is generated via XcodeGen (`project.yml`).
  - `tools/` — Playwright UI tests (`tools/ui-tests/`), demo server (`tools/demo-server.py`), static site builder (`tools/pages/`), metadata/locale checks, and Kotlin JVM regression harnesses.
- **Single source of truth for the panel UI**: `android/app/src/main/assets/www/` (plain ES modules). Both `agent/PhoneBox.Agent` (embeds it at build time) and `ios/PhoneBox` (Xcode post-build `rsync --delete`) consume it directly. Never maintain a separate iOS or agent copy; rebuild the agent after panel edits.
- **Transport & proxy flow**:
  - The panel calls `/agent/*`; the native app (`AgentLink.kt`, `AgentClient.swift` / `PanelProxyPolicy.swift`) intercepts and forwards to agent `/api/*` with pinned TLS and credentials kept native.
  - Local settings/hooks: loopback HTTP `:8765`.
  - Android USB: phone `:8765` → `adb reverse` → dynamic agent loopback TLS (`agent/PhoneBox.Agent/UsbLink.cs`).
  - Wi-Fi: optional HTTPS (`:8766`) with pinned self-signed cert + Bearer token (`agent/PhoneBox.Agent/Lan.cs`).
  - iOS USB: agent connects via usbmuxd to phone `:8765` (HMAC-SHA256 using Wi-Fi token) and tunnels TLS to the agent's Wi-Fi listener (`agent/PhoneBox.Agent/IosUsbBridge.cs`). Requires prior Wi-Fi pairing and an active Wi-Fi listener.

## Build, Run & Test Commands

Prerequisites: `.NET 10 SDK`, `JDK 17`, `Android SDK Platform 35` (`ANDROID_HOME` or ignored `android/local.properties` `sdk.dir`), `Node 22` (≥20), `Python 3`. iOS requires macOS with `Xcode 16+` and `xcodegen`.

### Agent (.NET)

```sh
dotnet test agent/PhoneBox.Agent.Tests --nologo
dotnet test agent/PhoneBox.Agent.Tests --filter "FullyQualifiedName~<TestName>"
dotnet build agent/PhoneBox.Agent -f net10.0
```

- On Windows, pass `-f net10.0-windows10.0.19041.0` (or `-f net10.0`) explicitly because the project multi-targets.
- macOS builds invoke `/usr/bin/clang` automatically for `Unix/MacPasteboard.m`.
- **Isolated dev runs**: Always isolate from an installed agent using both `--config` and `--port` (`--port` also scopes the single-instance mutex), set an unmatched `deviceSerial` to prevent USB attachment, and disable auto-updates:
  ```sh
  dotnet run --project agent/PhoneBox.Agent -f net10.0 -- --config /abs/path/dev-config.json --port 18765
  ```
- Agent tests are self-contained (MQTT uses an in-process broker). Tests must not depend on fixed ports, wall clocks, or real user settings.

### Panel & UI Tests (Playwright / Demo)

```sh
# One-time setup (add --with-deps on Linux CI)
cd tools/ui-tests && npm ci && npx playwright install chromium

# Run all or a single spec (from tools/ui-tests)
npx playwright test
npx playwright test syntax-level.spec.js

# Live browser preview (serves /panel/ and /settings/ on http://127.0.0.1:8790)
python3 tools/demo-server.py
```

- Playwright runs against mocked APIs (`tools/pages/demo.js`), auto-building `.ui-site` and serving `:8781`. Local runs reuse any existing `:8781` server—stop stale servers if changes don't appear.
- `python3 tools/pages/build.py <dest>` **deletes `<dest>` completely** before writing.

### Metadata & Packaging Checks

```sh
python3 tools/check-release.py          # version sync, widgets/templates catalogs, README counts, demo pages, locales
python3 tools/test-winget-manifests.py
```

### Android

```sh
cd android
./gradlew lintDebug assembleDebug testDebugUnitTest --no-daemon --console=plain
./gradlew :app:testDebugUnitTest --tests 'net.oxog.phonebox.deskpanel.<Class>.<method>'
./gradlew lintRelease assembleRelease   # catches NewApi (> API 21) errors
```

- **Required order for Kotlin harnesses**: Run an Android Gradle build first so Gradle caches the Kotlin compiler (`GRADLE_USER_HOME`), then from repo root run:
  ```sh
  python3 tools/test-agent-stream.py
  python3 tools/test-bridge-checks.py
  ```
- **Release signing gotcha**: `android/app/build.gradle.kts` reads `PHONEBOX_STORE_FILE`, `PHONEBOX_STORE_PASSWORD`, `PHONEBOX_KEY_ALIAS`, `PHONEBOX_KEY_PASSWORD`; if missing or invalid, release builds silently fall back to debug signing.

### iOS (macOS only)

```sh
swift test --package-path ios/PhoneBox/PhoneBoxKit
swift test --package-path ios/PhoneBox/PhoneBoxKit --filter <Suite>.<test>

cd ios/PhoneBox
xcodegen generate
xcodebuild -project PhoneBox.xcodeproj -scheme PhoneBox -configuration Debug \
  -sdk iphonesimulator -destination 'generic/platform=iOS Simulator' \
  -derivedDataPath build CODE_SIGNING_ALLOWED=NO build
```

- `ios/PhoneBox/PhoneBox.xcodeproj/`, `Support/Info.plist`, and `build/` are generated/ignored. CI also verifies the built app bundles `PanelShim.js`, `www/index.html`, `www/main.js`, `www/widgets/basic.js`, `www/style.css`, and `Info.plist`.

### Setup Scripts

```sh
bash -n setup.sh && shellcheck setup.sh && python3 tools/test-unix-setup-phone.py
# PowerShell: Invoke-ScriptAnalyzer -Path setup.ps1 -Severity Error, ParseError
```

## Security, Privacy & Compatibility Rules

- **Security boundaries**: `agent/PhoneBox.Agent/Lan.cs`, `UsbLink.cs`, `IosUsbBridge.cs`, `RequestGate.cs`, `android/.../AgentLink.kt`, and `ios/.../PanelProxyPolicy.swift`. Expanding the phone allow-list in `Lan.cs` is an explicit security decision and requires justification.
- **Phone sends IDs only**: Never accept executable commands, filesystem paths, or arbitrary URLs from the phone (only narrowly opt-in Claude Code `replyOnStop` / `typedAnswers` text exceptions).
- **Gated desktop control**: Actions controlling the host must be behind a per-widget option checked via `Widgets(enabledPagesOnly: true)` and off by default.
- **No secrets to phone or logs**: Keep tokens, keys, calendar URLs, and commands out of `AgentConfig.ToPublic()` (including Smart Stack children) and logs.
- **Safe process spawning & DOM**: Launch processes with `ProcessStartInfo.ArgumentList` (never via a shell) with timeout/cancellation. Build panel/settings DOM with `textContent`, never `innerHTML` with agent, option, or network data.
- **Privacy**: No telemetry. Every new outbound network host requires a row in `PRIVACY.md` (host, payload, opt-out).
- **Android API 21 & Chromium 83 floor**:
  - `minSdk` is **21** (`android/app/build.gradle.kts` is authoritative; `.coderabbit.yaml` is stale and mentions 24). Guard API >21 calls and verify with `./gradlew lintRelease`.
  - Shared panel JS must parse in Chromium 83—avoid unpolyfillable syntax (`||=`, private methods, class static blocks) and run `npx playwright test syntax-level.spec.js`.

## Multi-File Change Checklists

- **New setting**: Add default + normalization in `agent/PhoneBox.Agent/Config.cs`, add to all 3 defaults (`config.default.json`, `config.default.linux.json`, `config.default.macos.json`), expose in settings UI, and explicitly decide `ToPublic()` visibility.
- **New widget**: Add catalog entry in `agent/PhoneBox.Agent/widgets.json`, module in `android/app/src/main/assets/www/widgets/`, icon in `WIDGET_ICONS` (`android/app/src/main/assets/www/main.js`), update `README.md` widget count, and add a mock in `tools/pages/demo.js` (must render an empty state with no native bridge). Verify with `python3 tools/check-release.py`.
- **Locale changes**: Update shared `assets/www/i18n.js` / `locale-*.js`, Android `res/values-*/strings.xml`, Windows `TrayStrings.<culture>.resx`, and localized READMEs; run `python3 tools/sync-locales.py`, `python3 tools/check-release.py`, and Playwright `i18n*.spec.js`.
- **Versioning & PR scope**: Leave version bumps and `CHANGELOG.md` to the maintainer. Write code, comments, UI text, and commits in English. Formatting follows `.editorconfig` (4 spaces C#/Kotlin/Python, 2 spaces JS/JSON/YAML/XML, LF except `.cmd/.bat`). See `CONTRIBUTING.md`, `docs/DEVELOPMENT.md`, and `docs/RELEASING.md` for full PR and release details.
