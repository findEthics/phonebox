# Spec: OpenCode month-to-date token usage — V1

## Objective

Show OpenCode token usage on PhoneBox’s existing **AI quotas** page, grouped by provider and model, from midnight on the first day of the current month through the time of the reading, using the desktop’s local time zone. Label it **Month-to-date usage**. No hosted OpenCode account or CodexBar is needed. This is recorded usage; there is no quota percentage or remaining allowance.

## Project structure and style

- The .NET 10 agent reads the local OpenCode SQLite data in the background and serves the latest result through the existing `opencode` entry in `/api/quotas`. The shared panel in `android/app/src/main/assets/www/widgets/basic.js` renders it.
- Use the repo’s C# and JavaScript conventions and keep the panel compatible with Chromium 83. Example display: `Month-to-date usage · Model A · 1.2M tokens`.

## Acceptance and testing

- Read current V2 and legacy usage in read-only mode. Verify how overlapping records are identified before combining totals; do not silently double count. Keep different providers separate even if their model IDs match.
- Test the month boundary in a non-UTC time zone, prior-month exclusion, both database layouts, and provider/model grouping. Define the total from the stored token fields without counting both a reported total and its components.
- Distinguish an empty month from an unavailable reading. Keep `/api/quotas` responsive if the database is missing, busy, or incompatible. Verify the OpenCode card with a mocked usage response and preserve other providers’ displays.

## Verification commands

```sh
dotnet test agent/PhoneBox.Agent.Tests --nologo
dotnet build agent/PhoneBox.Agent -f net10.0
cd tools/ui-tests
npx playwright test opencode-quota.spec.js syntax-level.spec.js
```

## Boundaries

- Keep the database read-only and send aggregate usage only. No prompts, session content, or credentials go to the phone.
- Ask before adding a dependency or changing the OpenCode database schema. No rolling windows, quota estimates, or changes to permission handling in this feature.
