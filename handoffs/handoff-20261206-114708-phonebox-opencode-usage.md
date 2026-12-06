## Objective
- Maintain the personal `findEthics/phonebox` fork on macOS and a USB-connected Android phone, with OpenCode sessions, phone approvals, and local month-to-date token usage.

## Important Details
- Repo: `/Users/susuresh/genie/phonebox`, `main`; origin `git@github-personal:findEthics/phonebox.git`; local author `findEthics <finds_ethics.0j@icloud.com>`. No further commits or pushes without explicit authorization.
- Fork defaults: `updates.auto = false` and `updates.repo = findEthics/phonebox` (including blank normalization), pushed in `bed62861`. Upstream pairing/QR links (`Program.cs`, `Pairing.cs`), setup/release scripts, demo, `bucket/`, and `packaging/winget/` still reference `ersinkoc` intentionally.
- Live desktop agent: `http://127.0.0.1:8765`, app installed at `~/Library/Application Support/PhoneBox/app`, launchd plist `~/Library/LaunchAgents/net.oxog.phonebox.agent.plist`. Use `PATH="/opt/homebrew/opt/dotnet@10/bin:$PATH" DOTNET_ROOT=/opt/homebrew/opt/dotnet@10/libexec ./scripts/install.sh --autostart` to rebuild/reinstall; installed SDK is .NET 10.0.404.
- Physical phone: `RF8N201KN4H` (Samsung SM-N770F, Chromium 111 WebView); LAN off, connected over USB. Target it explicitly: `/opt/homebrew/bin/adb -s RF8N201KN4H`. Emulators `emulator-5558` and `emulator-5590` were also attached and caused non-blocking `AdbReverse` warnings. Android uses JDK 17 (`/opt/homebrew/opt/openjdk@17/libexec/openjdk.jdk/Contents/Home`) and SDK Platform 35 (`~/Library/Android/sdk`).
- The panel has one source tree, `android/app/src/main/assets/www/`, but is bundled separately by Android and the desktop agent. Updating launchd only updates the desktop preview, not the physical phone. For shared-panel changes, also build `cd android && ./gradlew assembleDebug --no-daemon --console=plain`, then install the rebuilt APK in place with `adb -s RF8N201KN4H install -r android/app/build/outputs/apk/debug/app-debug.apk` from the repo root and launch `net.oxog.phonebox.deskpanel/.MainActivity`. `android run` returned only an update notice and did not install the APK here; `adb install -r` succeeded and retained settings.
- Live settings: OpenCode sessions, session titles, and phone approvals enabled; `onlyWhenAway: false`; shared `codexBar.providers` is `["opencode"]`. Pages: Home, AI quotas, OpenCode (full-screen sessions list), Sessions, System, Shortcuts (Orca), disabled Focus and World. The desktop preview is `http://127.0.0.1:8765/#pages` (panel iframe `/panel/?preview=1`).
- OpenCode v2.4.2: approvals use the local service (`~/.local/state/opencode/service.json`); the shared PhoneBox overlay works on any companion page and is disabled in desktop preview. If the TUI is launched with `--auto`, it replies `once` before PhoneBox polls (reproduced within 355 ms). Resume without `--auto`, e.g. `/opt/homebrew/bin/opencode --session ses_db502e55effedt54MODAUANtMe`. OpenCode rules must resolve to `ask` to show a card.
- Usage requirement supersedes rolling windows: current calendar month from midnight on the first in the Mac's local time zone through the reading, grouped by provider/model. These are recorded tokens, not remaining quota. Local SQLite (~4.1 GB, WAL) is opened read-only with `sqlite3`. V2 `session_message` uses its timestamp index; legacy `message` uses the session-and-timestamp index. Sampled migrated assistant messages matched on ID, session, and timestamp; favor a V2 message with a token object and count legacy-only records. Legacy reported totals and V2 component sums agreed for 5,982 sampled matching rows with totals. No prompt or session content leaves the agent via this feature.
- No hosted OpenCode account or CodexBar is required for local usage. CodexBar 0.85.0 remains installed with its OpenCode provider enabled; it serves hosted Zen/Go account quotas only and had reported missing `opencode.ai` cookies for this user's custom/enterprise providers. An available local reading takes precedence; a working hosted quota can still be shown if local usage is unavailable.

## Work State
### Completed
- Added `AGENTS.md` and pushed it in `dc7fb9cb`. Verified update defaults on the installed agent. Enabled OpenCode sessions and confirmed live `/api/work` and panel rendering. Added the OpenCode sessions page and an Orca shortcut (`open -a Orca`); verified the shortcut appears in the preview.
- Tested OpenCode approvals end to end in the current session. After relaunching without `--auto`, a synthetic `read` request for `.phonebox-dialog-test` reached PhoneBox; the user tapped Allow on the phone, and the agent log recorded `allow from the phone` for `per_24b155264001D4IzxCd8uZm6U6` after OpenCode accepted the reply. Temporary permission rule was removed; no file was read.
- User approved month-to-date implementation. `OpenCodeUsage.cs` reads and aggregates both SQLite layouts; `QuotaMonitor` refreshes independently in the background for an enabled quota widget and exposes `source: opencode-local` plus `openCodeUsage` on `/api/quotas`. The card shows total, scrollable provider/model rows, and distinct empty/unavailable states. Added a .NET SQLite fixture and Playwright coverage.
- Verified agent build (`dotnet build agent/PhoneBox.Agent -f net10.0`), full .NET suite (5,420 passed, 0 failed; `--no-build --nologo --blame-hang-timeout 75s`), five Playwright checks (`opencode-quota.spec.js`, `syntax-level.spec.js`), `tools/check-release.py`, and `git diff --check`.
- Verified isolated and installed agents against the real DB: month started Dec 1, 2026 at 00:00 CET, six provider/model groups, aggregate matches the row sum. Reinstalled the launchd agent and verified the live preview. Diagnosed the phone's stale `No data` card as an old bundled APK; rebuilt and installed in place. Physically verified **AI quotas → OpenCode** shows **515.8M tokens** and six rows on the Samsung. Screenshot: `/private/var/folders/d4/g73rwlh56w3b712vq80zl2y40000gn/T/opencode/phonebox-mtd-phone.png`.

### Active
- No implementation in progress. Usage code, tests, and `SPEC-opencode-month-to-date.md` are installed locally and were pushed to `main` in `58606ad5`.

### Blocked
- No known blocker for local usage or phone approvals. The Orca shortcut has not been tapped on the physical phone. iOS was not tested.

## Next Move
1. Leave CodexBar installed unless the user asks to disable or uninstall it.
2. Verify the Orca shortcut on the physical phone if requested.

## Relevant Files
- `AGENTS.md`: fork defaults, build/verification commands, security and compatibility boundaries.
- `SPEC-opencode-month-to-date.md`: approved usage scope and acceptance criteria.
- `agent/PhoneBox.Agent/OpenCodeUsage.cs`, `QuotaMonitor.cs`, `Config.cs`, `CodexBar.cs`: reader, background refresh and provider selection, widget opt-in, and hosted fallback.
- `agent/PhoneBox.Agent/OpenCodeApprovals.cs`, `OpenCodeSessions.cs`, `Program.cs`: approval polling and replies, session discovery, `/api/quotas`, `/api/approvals`, and `/api/work` routes.
- `android/app/src/main/assets/www/widgets/basic.js`, `style.css`, `main.js`, `index.html`: usage widget and globally shared approvals overlay.
- `agent/PhoneBox.Agent.Tests/OpenCodeUsageTests.cs`, `tools/ui-tests/opencode-quota.spec.js`: database and card checks.
- `scripts/install.sh`, `android/app/build/outputs/apk/debug/app-debug.apk`: deployment entry point and rebuilt device artifact.
- `~/.local/share/opencode/opencode.db`, `~/.local/state/opencode/service.json`, `~/Library/Application Support/PhoneBox/agent.log`: local usage store, authenticated loopback service discovery, and phone approval reply evidence.
