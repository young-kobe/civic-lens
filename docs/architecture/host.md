# Host

## Purpose

The Host is the composition root, the CLI, and the authenticated web workspace. The shared Razor component library that both private pages and the public server pages render lives in `CivicLens.PublicWeb`. Host keeps the review pages and the public page components that need Application types. This page also records the agreed production hosting plan.

## Decisions

- The workspace uses Blazor static server-side rendering. Only the owner Sources page uses interactive Blazor Server, for live check status.
- Enhanced navigation is off, so every page does a full load.
- Razor components are the reusable presentation unit. Shared components take explicit display data and styling. They never read operational storage or decide editorial state.
- Private pages and public server pages render the same components, so evidence looks the same on both surfaces.
- Presentation choices must not move editorial rules into UI code.
- The workspace uses Instrument Sans, neutral surfaces and semantic colors for changes, status and focus.
  The [public site](public-site.md#theme) owns the public palette and type choices.
  Both use self-hosted fonts. `PublicFoundationTests.ThePublicAssetsShipTheLicenseOfEveryFontTheyShip` checks the embedded licenses.
- House maps use the committed assets `data/districts-118.json` and `data/districts-119.json` in PublicWeb. `tools/render-district-geometry.py` makes each from its matching Census cartographic boundary KML. The 118th Congress uses the 2023 file; the 119th uses the 2024 file, both at 1:20,000,000 scale. The tool pins each KML member by size and sha256, and fails when either differs. It projects the lower 48 with an Albers equal-area conic projection. It moves Alaska and Hawaii into scaled insets. It keeps about 25 percent of the points and rounds to whole units at 800 px wide. State outlines come from the district shapes, so their borders match. The tool lists DC, PR, GU, VI, AS, and MP as delegate areas with no shape. The PublicWeb assembly embeds both assets. `VoteMapGeometry` loads a requested Congress once and checks its Congress and Census URL. State outlines are computed only when a Senate map needs them, using the 119th asset. See [operations](../operations.md#verification) for the offline commands.
- `OfficialPortrait` is the one component that shows the portrait of an official. It takes the profile and the release root path. It shows a figure with the image at its size, the alt text "Official portrait of {name}", and the credit. With no photo it shows an inline placeholder of the same frame. It adds the line "No portrait is shown for this official." A withheld photo gets the same line. The `Compact` option is for the cards of the officials list. It makes the figure small and loads the image lazily. It drops the placeholder line. The `ShowCredit` option hides the credit line of a photo. The frame is in `public.css`, with theme tokens only and no filter in dark mode. The official page and the officials list use it.
- Four global stylesheets hold all styles: `theme.css`, `app.css`, `public.css`, and `review.css`. Markup has no inline styles.
- Docker Compose runs production on the Jetson independently of the development machine. Auth0 authenticates reviewers.
- The [backup procedure](../operations.md#backups) covers the operational database, configuration, evidence and releases.
  Restic encrypts snapshots locally before sending them to R2. The owner holds the key.

## Invariants

Each line gives the rule, what enforces it, and the test that protects it. Cross-feature invariants are in [architecture](../architecture.md#invariants).

- Public text needs contrast of at least 4.5 to 1 in both themes.
  The header edge and the against-party mark need 3 to 1 on their reference surfaces.
  `theme.css` defines these colors. Test `PublicFoundationTests.ThePublicTokensReachFourAndAHalfToOneInBothThemesOnTheSurfacesThatShowThem`.
- Only configured subjects get roles, whatever role claims arrive. Enforced by the Host role mapping. Test: `ReviewAuthorizationTests.OnlyExplicitSubjectsReceiveRolesRegardlessOfSuppliedRoleClaims`.
- A post without a valid antiforgery token changes nothing. Enforced by ASP.NET Core antiforgery. Test: `ReviewWorkspaceTests.ForgedPostsCachedPagesAndForeignHostsAreRefusedAsync`.
- A reviewer cannot publish. Enforced by `ReviewAuthorization.RequireOwner` in `PublishRelease`. Test: `PublishReleaseTests.ReviewerCannotPublishBecauseOnlyTheOwnerSpeaksForTheSite`.
- Retained evidence renders as text, never as markup. Enforced by Razor encoding. Test: `ReviewWorkspaceTests.RetainedEvidenceIsShownAsTextNeverAsMarkupAsync`.
- Only `worker health` defines a healthy worker. The host alert script uses its exit status and has no second rule. Enforced by `deploy/scripts/check-health.sh`. No test.
- `worker health` exits 1 for a dead worker, and 3 (`WorkerHealthCommand.ReleaseFullExitCode`) when the worker is healthy and the release is full. A dead worker wins, so exit 1 also covers a full release. Enforced by `WorkerHealthCommand`. Tests: `WorkerHealthReleaseCapacityTests.ADeadWorkerWithAFullReleaseExitsOneAndStillPrintsTheCapLineBecauseTheDeadWorkerAlarmMustNotBeHidden` and `WorkerHealthReleaseCapacityTests.AHealthyWorkerWithAFullReleaseExitsWithTheReleaseFullCodeBecauseTheCapNeedsAnOwnerAndNotARestart`.
- The alert script keeps one marker for each problem: `disk`, `worker`, and `release-full`. One alarm does not silence another, and a clear check removes only its own marker. Enforced by `deploy/scripts/check-health.sh`. No test.
- One rule turns off every CSS transition and animation when the reader asks for reduced motion. Enforced by the `prefers-reduced-motion` block of `app.css`, which both shells load. No other stylesheet holds a motion guard. Test: `PresentationArchitectureTests.OneRuleInTheSharedStylesheetTurnsOffEveryTransitionAndAnimationForReducedMotion`.
- Markup has no inline styles. Enforced by `PresentationArchitectureTests`. Test: `PresentationArchitectureTests.MarkupCannotStyleItselfSoComponentsStayTheOnlyStyleOwners`.

## Behavior

### Web host

Host uses the ASP.NET Core Web SDK and its shared framework. `review [port]` serves the workspace on IPv4 loopback, behind an HTTPS reverse proxy. It is not deployed yet. The default port is 5081.

- Startup ignores ambient web endpoint configuration and serves only its own static assets.
- A request whose Host header does not match the configured origin gets 400.
- Responses send a strict content security policy that includes `font-src 'self'` and `base-uri 'self'`.
- Sign-out is `POST /Review/Logout` with an antiforgery token. It clears the application session, not the Auth0 identity-provider session.
- The workspace pins its effective scheme to HTTPS and does not trust forwarded headers.
- The listener expects a same-host proxy. Isolated container networking needs an explicitly reviewed deployment configuration.
- Previously issued cookies are checked again against the server subject configuration, so an access change also applies to them.
- Cookies are secure, HttpOnly, and non-sliding, and they expire after eight hours.
- Data-protection keys persist across restarts in `CIVIC_LENS_REVIEW_KEY_DIRECTORY`. On Unix the application restricts that directory to its owner. The application does not encrypt the keys at rest.
- Offline tests check subject authorization and HTTP workflows with isolated test signing keys. They do not exercise a live Auth0 tenant.

Pages call Application handlers for editorial and collection actions. Evidence pages are described in [documents](documents.md#evidence-pages).

### Logging

- Workers and review pages log each caught failure through `ILogger<T>` with the full exception.
- Among the batch CLI commands, only `worker` writes logs. It writes them to stderr, so JSON on stdout stays clean.
- The review workspace builds its own console provider. It writes warnings and errors to stderr.
- CLI results and usage errors stay on the console.

### Presentation

Light and dark themes follow the system setting. A toggle on both surfaces stores an override for each browser. The review workspace uses a denser layout where the task needs it.

The shared component library lives in two projects. `src/CivicLens.PublicWeb/Components` holds the components that published pages use. `src/CivicLens.Host/Components` holds review and collection controls and components that need Host types.

Host holds these components:

| Folder | Components |
|---|---|
| `Layout` | `WorkspaceLayout`, the app shell with a side rail and top bar |
| `Ui` | `ActivityFeed`, `HealthList`, `Drawer`, `Toolbar`, `Stat`, `StatStrip`, `Choice`, `TechnicalDetails`, and `LayoutSwitch`; `FeedItem` and `HealthItem` hold their review data |
| `Evidence` | `DocumentComparisonView` (redline and side-by-side), `Redline`, `RedlineExcerpt` |

PublicWeb holds these components:

| Folder | Components |
|---|---|
| `Ui` | General controls: `Button`, `Panel`, `PageHeader`, `DataTable`, `TableCell`, `Pager`, `FilterTabs` (a nav of links from `FilterTab.Link`; tested by `FilterTabsTests`), `Notice`, `EmptyState` (title, text, `ChildContent`, then `Action`; tested by `EmptyStateTests`), `Field`, `TabSet`, `ThemeToggle`, `IconFrame` (owns the SVG tag), `Icon` (the closed `IconName` list), `PartyBar` (one bar of labeled party segments with patterns and a legend; `PartyTones` owns the red and blue party colors and the party order), `InfoPopover` (a button with an accessible name that opens a short note; `Term` uses the same popover), `ContextLink` (a link whose hidden suffix names its target), `CellTitle` (a table title that is a link when it has an address, else plain text) |
| `Evidence` | `RecordView`, `StatementRecord`, `CitationQuote`, `DateEvidenceLine`, `SourceLineLink`, `SourceLinesNote`, `DocumentText` |

`Tone` and `ToneClass.Suffix` remain in PublicWeb. Public and Host controls use the same CSS suffix rule.

`StatementRecord` wraps `RecordView` for one statement revision. It shows the headline, the summary, and the statement date with its evidence quote. It also shows speakers by configured name, other speakers, issues, policy areas, bill numbers, and each quotation with its kind.

Pages compose these components. The comparison page, the draft editor, and published record pages render the same `DocumentComparisonView`.

`CivicLens.PublicWeb` owns every static file that public pages use, including the files that the review UI also uses. They sit in `src/CivicLens.PublicWeb/wwwroot/`. Host serves them from the library as static web assets at the root, so the review URLs do not change. `StaticWebAssetBasePath` in the PublicWeb project file sets the root path. `PublicApi` reads the same files as embedded resources of PublicWeb. Enforced by the two project files. Test: `PresentationArchitectureTests.PublicWebOwnsEverySharedStaticFileAndHostKeepsOnlyReviewFiles`. Files that only the review UI uses stay in `src/CivicLens.Host/wwwroot/`. The `verify` job in `.github/workflows/ci.yml` publishes Host and fails unless `out/wwwroot` holds `css/app.css`, `js/app.js`, `favicon.svg`, and `fonts/newsreader.woff2`. Removing `StaticWebAssetBasePath` makes that step fail. No test checks the served URLs. `theme.css` owns color tokens, fonts, and both themes. `app.css` owns the styles that both the review UI and the public pages use. `public.css` owns the styles that only public pages use. `review.css` owns the styles that only the review UI uses. A public page loads `theme.css`, `app.css`, then `public.css`. The review UI loads `theme.css`, `app.css`, then `review.css`. A style that both sides use moves to `app.css`. A style with no user is deleted.

`PresentationArchitectureTests` enforces presentation ownership:

- Theme colors live only in `theme.css`, and every dark token has a light default.
- Markup has no style tags or style attributes.
- There are no `*.razor.css` or `*.cshtml` files.
- Only `App.razor` and `PublicPage.razor` own `html`, `link`, and `script` tags, and both shells load the same theme.
- Each shell loads only its own stylesheet and script, after `app.css` and `app.js`. `App.razor` loads `review.css` and `review.js`, and never `public.css` or `public.js`. It loads `blazor.web.js` before `review.js`, because `review.js` starts Blazor. The release lists `public.css` and `public.js`, and never `review.css` or `review.js`. Enforced by `App.razor`, `PublicPage.razor`, and `PublicAssets`. Test: `PresentationArchitectureTests.EachShellLoadsOnlyItsOwnStylesheetAndScriptAfterTheSharedOnes`.
- Three scripts hold the behavior, after `theme.js`. `app.js` holds what both surfaces use: the theme toggle, the comparison layout switch, the linked highlight, and the segmented thumb. `public.js` holds the menu sheet, the ZIP lookup, the remembered members, the member finder, the vote map views, and fold opening. It also holds table paging and the report form. Server pages own search, the list filters, and the list order. `review.js` holds tabs, notice dismissal, the dialog focus trap, table scroll shadows, the unsaved changes guard, and the start of Blazor. The scripts share no global. A tab switch measures only the tabs, so a segmented switch inside a hidden tab pane keeps its plain fallback style. No pane holds one today. No test, because the repository has no JavaScript test harness.
- A selector lives in one of `app.css`, `public.css`, and `review.css`. A selector with a `.public-` class lives only in `public.css`. A rendered public page uses no class that only `review.css` defines.
- Only shared components render `del` and `ins`.
- One shared vote row serves every public page that lists votes. `SharedVoteRows` in `PublicWeb` has a list mode, which Home uses, and a single-member mode, which the official page uses and the bill page will reuse. No page adds its own vote row markup or CSS. The cast badge has one owner, `SharedVoteCast`, which `SharedVoteRows`, the linked vote of a statement, and the member table of the vote page use. Enforcers: `SharedVoteRows` and `SharedVoteCast`. Tests: `SharedVoteRowsTests`, `VoteDetailPageTests.TheMemberTableShowsEachCastThroughTheSharedCastBadgeWithItsSide`, and `OfficialProfilePageTests.AVoteRowKeepsItsCongressSessionKindWordsAndOnlyTheCastOfTheOfficialWithoutAName`.
- The lede rules of an office holder have one owner, `OfficeLede` in `PublicWeb`. The tenure and the unbroken stretches of terms have one owner, `OfficeTenure`. The server official page calls both. Enforcers: `OfficeLede` and `OfficeTenure`. Tests: `OfficialProfilePageTests.TheLedeRulesHaveOneOwnerInOfficeLede` and `OfficialPageEndpointsTests.TheTenureSentenceFollowsTheRoleAndComesBeforeTheTermEndAndAnOfficialWithNoHouseOrSenateTermHasNone`.

### Health alerts

A systemd timer runs `deploy/scripts/check-health.sh` every 10 minutes on the host. The script runs `worker health` and treats exit 1 and any code except 0 and 3 as an unhealthy worker. It has no second definition of healthy. Exit 3 means a healthy worker with a full release. It sends its own "release is full" email. It also checks that free space under the data root is at least 10 GB. For each problem, it sends one email through `deploy/scripts/send-alert.sh`, which the unit failure alert also uses. A marker file for each problem in `/run/civic-lens` stops repeat email until the problem clears or the host reboots. See [health alerts](../operations.md#health-alerts).

## Storage and contracts

- The Razor component build adds the SDK-managed `Microsoft.AspNetCore.App.Internal.Assets` entry to the Host package lock file.
- `PublicApi` serves the shared and public stylesheets and scripts, and the fonts, from the files of PublicWeb.

## Code map

| Concern | Files |
|---|---|
| Entry point and commands | `src/CivicLens.Host/Program.cs` |
| Owner command rules and JSON output | `src/CivicLens.Host/OwnerCommand.cs`, `src/CivicLens.Host/CommandOutput.cs` |
| App shell and routes | `src/CivicLens.Host/Components/App.razor`, `src/CivicLens.Host/Components/Routes.razor`, `src/CivicLens.Host/Components/Layout/WorkspaceLayout.razor` |
| Public portrait | `src/CivicLens.PublicWeb/Publication/OfficialPortrait.razor` |
| Shared evidence components | `src/CivicLens.Host/Components/Evidence/DocumentComparisonView.razor`, `src/CivicLens.PublicWeb/Components/Evidence/RecordView.razor`, `src/CivicLens.PublicWeb/Components/Evidence/StatementRecord.razor` |
| Styles and scripts | `src/CivicLens.PublicWeb/wwwroot/css/theme.css`, `src/CivicLens.PublicWeb/wwwroot/css/app.css`, `src/CivicLens.PublicWeb/wwwroot/css/public.css`, `src/CivicLens.Host/wwwroot/css/review.css`, `src/CivicLens.PublicWeb/wwwroot/js/theme.js`, `src/CivicLens.PublicWeb/wwwroot/js/app.js`, `src/CivicLens.PublicWeb/wwwroot/js/public.js`, `src/CivicLens.Host/wwwroot/js/review.js` |
| Workspace wiring | `src/CivicLens.Host/Review/ReviewWorkspace.cs` |
| Sources page | `src/CivicLens.Host/Collection/SourcesPage.razor` |
| Health and failure alerts | `deploy/scripts/check-health.sh`, `deploy/scripts/send-alert.sh`, `deploy/scripts/alert.sh`, `deploy/systemd/civic-lens-health.service`, `deploy/systemd/civic-lens-health.timer` |
| Presentation tests | `tests/CivicLens.Tests/Architecture/PresentationArchitectureTests.cs` |

## Limits and planned work

The Jetson is a single point of failure. A database outage stops live reads. Cached pages can remain available.
A scheduled backup does not guarantee recovery. Check the last successful snapshot and rehearse a restore.

Follow the [production runbook](../operations.md#production-runbook) for access, login, restart, capacity and recovery checks.
A hosting move is [outside this release](../roadmap.md#scope-limits).
