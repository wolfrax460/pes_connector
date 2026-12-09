# ADR-0003 — Eight-page WinForms shell, no invented status

Date: 2026-12-09
Status: Accepted for Phase 1

## Context

The Phase 1 prototype was one scrolling form with a probe and a file picker. The design
references show a left navigation with Home, Host, Join, Game setup, Controllers,
Network status, Settings and About, in dark navy with electric blue accents.

Rewriting the UI in another toolkit would add risk without evidence. Weak PCs are the
target, so the shell must stay light: no animation loop when the window is idle, no
remote fonts, no web view.

## Decision

- Keep .NET 10 WinForms with `PerMonitorV2` DPI awareness.
- Use one shell form with a fixed left navigation and a page per area.
- Use the palette from the design notes: background `#081525`, surface `#10243A`, blue
  `#087AFF`, cyan `#27C5FF`, text `#F4F8FF`, muted `#9BB2CC`, border `#244463`, success
  `#37DA79`.
- Use vector drawing for the logo and the home hero. No image files, no external fonts.
- One column of full-width cards; nested rows are auto-sized table cells. This stays
  readable at 1024×600 with a scrollbar.
- Show a value only when it was measured. Otherwise show "not measured", "not running" or
  "not qualified". No fake rooms, no fake latency, no fake readiness.
- Give every interactive control an accessible name and a tab stop.
- Reduce vertical work: no timer runs on a hidden page except the shared pad poll.
- Offer a `--ui-smoke` mode that builds the shell, renders each page and can save a PNG,
  so layout regressions are checkable without manual clicking.

## Alternatives

| Option | Why not chosen |
| --- | --- |
| WPF | Larger rewrite, no measured gain, heavier startup on 4 GB machines. |
| Web UI in WebView2 | Extra runtime, more memory, harder offline install. |
| Keep the single form | Fails the accepted design direction and the page list. |

## Consequences

- The UI matches the references closely enough for a Phase 1 review.
- 125 % and 150 % DPI are untested; `PerMonitorV2` and anchored cards should scale, but
  that needs a real check on a scaled display.
- Reports from the shell must be kept truthful; reviewers should reject any new label that
  shows a result the app did not measure.
