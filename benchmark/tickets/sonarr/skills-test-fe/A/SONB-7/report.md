# SONB-7 · fixed

every check passed.

- **Branch:** `stangent/fix-SONB-7` from `4d74ce1`; never pushed, no pull request (D347).
- **Worktree:** `.stangent/fix/SONB-7/worktree`
- **Given:** the ticket, the code, the failing test and the finder's files (`--context files`)
- **Model:** claude-sonnet-5-5, medium effort
- **Cost:** $0.36 of the ticket's $3 (the proof $0.14); 2 fixer call(s)

## Plan

- `frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx` · `ts|frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx#CalendarMissingEpisodeSearchButton` · why: ticket ""search for missing" in calendar tab is not doing anything" · reaches: `frontend/src/App/App.tsx`, `frontend/src/App/AppRoutes.tsx`, `frontend/src/Calendar/CalendarPage.tsx`, `frontend/src/bootstrap.tsx`, `frontend/src/index.ts`

## Checks

| round | check | result | what it found |
|---|---|---|---|
| 1 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 1 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 1 | style | ⚪ not checked | the repo's linters couldn't run: eslint for frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx: configured, but no node_modules/.bin/eslint in the checkout (install the repo's packages) |
| 1 | build | ➖ skipped | the proof's test target has no build command; the tests check builds what it runs |
| 1 | tests | ❌ failed | different-failure: the test still fails, but not the way the proof did: the reported failure looks gone and something else fails, perhaps the test's own setup; compare the two messages; 1 browser spec file(s) run whole (the proof's own and 0 near the change) |
| 2 | plan | ✅ passed | 1 change(s): every point and quote checks out |
| 2 | files | ✅ passed | 1 file(s) edited, each planned or in a planned file's reach |
| 2 | style | ⚪ not checked | the repo's linters couldn't run: eslint for frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx: configured, but no node_modules/.bin/eslint in the checkout (install the repo's packages) |
| 2 | build | ➖ skipped | the proof's test target has no build command; the tests check builds what it runs |
| 2 | tests | ✅ passed | the test passes here and nothing new fails; 1 browser spec file(s) run whole (the proof's own and 0 near the change) |
| 2 | test-reach | ✅ passed | the proof's spec opens /calendar, which the planned point CalendarMissingEpisodeSearchButton reaches (screen-level: browser specs aren't linked to code points) |

## Last failed check: tests (round 1)

````text
{
  "commit": "013ccc79042c243063a100b25f3eafef1d90fa1d-dirty",
  "newFailures": [],
  "othersChecked": true,
  "passed": false,
  "reason": "the test still fails, but not the way the proof did: the reported failure looks gone and something else fails, perhaps the test's own setup; compare the two messages; 1 browser spec file(s) run whole (the proof's own and 0 near the change)",
  "result": "different-failure",
  "runs": [
    {
      "file": "e2e/stangent/calendar-search-missing.spec.ts",
      "line": 49,
      "message": "failed on an assertion at line 49, not the named one at line 54: Error: \u001B[2mexpect(\u001B[22m\u001B[31mlocator\u001B[39m\u001B[2m).\u001B[22mtoBeEnabled\u001B[2m(\u001B[22m\u001B[2m)\u001B[22m failed\n\nLocator:  getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\nExpected: enabled\nReceived: disabled\nTimeout:  5000ms\n\nCall log:\n\u001B[2m  - Expect \"toBeEnabled\" getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' }) with timeout 5000ms\u001B[22m\n\u001B[2m  - waiting for getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\u001B[22m\n\u001B[2m    12 × locator resolved to <button disabled title=\"Search for Missing\" class=\"PageToolbarButton-module_toolbarButton_hYfdz Link-module_link_j16Dm PageToolbarButton-module_isDisabled_687QT Link-module_link_j16Dm isDisabled\">…</button>\u001B[22m\n\u001B[2m       - unexpected value \"disabled\"\u001B[22m\n",
      "ms": 6156,
      "result": "failed-other"
    },
    {
      "file": "e2e/stangent/calendar-search-missing.spec.ts",
      "line": 49,
      "message": "failed on an assertion at line 49, not the named one at line 54: Error: \u001B[2mexpect(\u001B[22m\u001B[31mlocator\u001B[39m\u001B[2m).\u001B[22mtoBeEnabled\u001B[2m(\u001B[22m\u001B[2m)\u001B[22m failed\n\nLocator:  getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\nExpected: enabled\nReceived: disabled\nTimeout:  5000ms\n\nCall log:\n\u001B[2m  - Expect \"toBeEnabled\" getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' }) with timeout 5000ms\u001B[22m\n\u001B[2m  - waiting for getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\u001B[22m\n\u001B[2m    12 × locator resolved to <button disabled title=\"Search for Missing\" class=\"PageToolbarButton-module_toolbarButton_hYfdz Link-module_link_j16Dm PageToolbarButton-module_isDisabled_687QT Link-module_link_j16Dm isDisabled\">…</button>\u001B[22m\n\u001B[2m       - unexpected value \"disabled\"\u001B[22m\n",
      "ms": 5696,
      "result": "failed-other"
    },
    {
      "file": "e2e/stangent/calendar-search-missing.spec.ts",
      "line": 49,
      "message": "failed on an assertion at line 49, not the named one at line 54: Error: \u001B[2mexpect(\u001B[22m\u001B[31mlocator\u001B[39m\u001B[2m).\u001B[22mtoBeEnabled\u001B[2m(\u001B[22m\u001B[2m)\u001B[22m failed\n\nLocator:  getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\nExpected: enabled\nReceived: disabled\nTimeout:  5000ms\n\nCall log:\n\u001B[2m  - Expect \"toBeEnabled\" getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' }) with timeout 5000ms\u001B[22m\n\u001B[2m  - waiting for getByRole('main', { name: 'Calendar' }).getByRole('button', { name: 'Search for Missing' })\u001B[22m\n\u001B[2m    11 × locator resolved to <button disabled title=\"Search for Missing\" class=\"PageToolbarButton-module_toolbarButton_hYfdz Link-module_link_j16Dm PageToolbarButton-module_isDisabled_687QT Link-module_link_j16Dm isDisabled\">…</button>\u001B[22m\n\u001B[2m       - unexpected value \"disabled\"\u001B[22m\n",
      "ms": 5795,
      "result": "failed-other"
    }
  ],
  "specs": [
    {
      "failing": [],
      "result": "passed",
      "runs": [
        {
          "failing": [],
          "message": "",
          "result": "passed"
        }
      ],
      "spec": "e2e/stangent/calendar-search-missing.spec.ts",
      "why": "proof"
    }
  ],
  "testChanged": null
}
````

## Edited files

- `frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx`

## Same code elsewhere, not changed

The fix replaced these lines, and they still appear here. The test passes either way; check whether the bug lives here too (D360).

- `import moment from 'moment-timezone';` · `frontend/src/Calendar/Agenda/AgendaEvent.tsx:2`, `frontend/src/Calendar/Day/CalendarDay.tsx:2`, `frontend/src/Calendar/Day/CalendarDays.tsx:2`, `frontend/src/Calendar/Day/CalendarTableHeader.tsx:1`, `frontend/src/Calendar/Day/DayOfWeek.tsx:2`, `frontend/src/Calendar/Day/DaysOfWeek.tsx:1`, `frontend/src/Calendar/Events/CalendarEvent.tsx:2`, `frontend/src/Calendar/Events/CalendarEventGroup.tsx:2`, `frontend/src/Calendar/Header/CalendarHeader.tsx:1`, `frontend/src/Components/Page/Page.tsx:1`
- `import { useCommands } from 'Commands/useCommands';` · `frontend/src/System/Tasks/Queued/QueuedTasks.tsx:2`
- `import useCalendar, {` · `frontend/src/Calendar/Calendar.tsx:19`, `frontend/src/Calendar/CalendarFilterModal.tsx:5`, `frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx:10`, `frontend/src/Calendar/CalendarPage.tsx:35`, `frontend/src/Calendar/Day/CalendarDay.tsx:8`, `frontend/src/Calendar/Header/CalendarHeader.tsx:9`
- `useCalendarRange,` · `frontend/src/Calendar/Header/CalendarHeader.tsx:14`
- `} from './useCalendar';` · `frontend/src/Calendar/Calendar.tsx:19`, `frontend/src/Calendar/CalendarFilterModal.tsx:5`, `frontend/src/Calendar/CalendarMissingEpisodeSearchButton.tsx:10`, `frontend/src/Calendar/CalendarPage.tsx:39`
- `const { start, end } = useCalendarRange();` · `frontend/src/Calendar/Header/CalendarHeader.tsx:35`

Next: a person reads the diff (`git diff 4d74ce1..stangent/fix-SONB-7`), then pushes and opens the pull request; stangent doesn't (D18, D347).
