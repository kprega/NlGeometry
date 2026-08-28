# NlGeometry

A Rhino 8 plugin that turns a natural-language description into placed CAD geometry. Type a sentence, get a scene: primitives, layouts, and positional constraints resolved deterministically and dropped into the active document with clean layers, groups, and names.

See [`DESIGN.md`](./DESIGN.md) for the architecture, the intermediate-representation grammar, the constraint solver's reference-resolution and unsatisfiability rules, the layout math, and the designs for the strongly-preferred tier that was documented but not built.

## Build

`NlGeometry.Core` and `NlGeometry.Rhino` target `net7.0`/`net7.0-windows`; `tests/NlGeometry.Core.Tests` targets `net8.0` because `Microsoft.NET.Test.Sdk` 17.14+ refuses to run on an out-of-support `net7.0` test host (see DESIGN.md's "Project Structure & Build" section for the full reasoning — a net8.0 test host consuming a net7.0 library is an ordinary, supported combination). A .NET SDK that can build both TFMs is required; this repo was built and tested throughout implementation with the .NET 8 and .NET 9 SDKs. Building `NlGeometry.Rhino` also needs the `net7.0-windows` targeting pack (installed with Visual Studio's ".NET desktop development" workload, or standalone via `dotnet workload install` / the Windows SDK). RhinoCommon 8.x is pulled from NuGet automatically on restore, referenced with `IncludeAssets="compile"` only — so `RhinoCommon.dll` itself is never copied into the plugin's own output directory; Rhino.exe supplies its own copy at load time, and shipping a second one risks a version clash.

```powershell
dotnet build NlGeometry.sln
```

This builds all three projects:
- `src/NlGeometry.Core` — pure `net7.0`, zero Rhino dependency, builds and tests on any OS.
- `src/NlGeometry.Rhino` — `net7.0-windows`, references RhinoCommon, and (because its `.csproj` sets `<TargetExt>.rhp</TargetExt>`) produces `NlGeometry.Rhino.rhp` instead of a `.dll`.
- `tests/NlGeometry.Core.Tests` — xUnit tests over Core only; `net8.0` per the note above; no Rhino install needed to run them.

For a release build (the one you'd actually install):

```powershell
dotnet build NlGeometry.sln -c Release
```

The plugin binary lands at `src/NlGeometry.Rhino/bin/Release/net7.0-windows/NlGeometry.Rhino.rhp`, with a `fixtures/` subfolder copied alongside it (the `.csproj` copies `fixtures/*.json` to the output directory, and `FixtureLlmClient` resolves fixtures relative to the plugin assembly's location — keep the two together if you move the `.rhp`).

Run the test suite:

```powershell
dotnet test tests/NlGeometry.Core.Tests
```

226 tests, all in `NlGeometry.Core.Tests`, covering the lexer, parser, semantic analyzer, dependency graph, constraint solver, all four layouts, the fixture client, the pipeline's repair routing, and every shipped fixture's round trip. `NlGeometry.Rhino` has no automated tests of its own — see DESIGN.md's "Testing" section for why, and for how its thin adapter layer is instead verified by a manual demo in Rhino 8 against the six example prompts, checked in the Layers and Objects panels.

## Install

Two equivalent ways to load the built plugin into Rhino 8:

1. **Drag and drop.** With Rhino 8 running, drag `NlGeometry.Rhino.rhp` from `src/NlGeometry.Rhino/bin/Release/net7.0-windows/` onto the Rhino window. Rhino will ask to trust the plugin the first time — accept.
2. **Plug-in manager.** Type `PlugInManager` at the Rhino command line (or Tools > Options > Plug-ins), choose Install, and browse to the same `.rhp` path.

Either way, confirm it loaded: type `NLG` at the command line and check that `NLGeometry` appears in the autocomplete list, or find "NlGeometry" listed and enabled under Tools > Options > Plug-ins.

## Usage

Type `NLGeometry` at the Rhino command line. Rhino prompts:

```
Describe the geometry you want:
```

Rhino's command line treats a space as equivalent to pressing Enter for unquoted input, so a multi-word prompt must be typed inside double quotes or it will be cut off at the first space and submitted early — e.g. type `"Create a cone of radius 3 and height 6 at the origin"`, quotes included. Pasting the prompt (rather than typing it) works either way, quoted or not.

Type a natural-language sentence and press Enter — for example:

```
Make a 3x3 grid of red cubes with 2 units of spacing.
```

The plugin then:

1. Sends the prompt to the configured `ILlmClient` (the shipped default is `FixtureLlmClient` — see Fixtures below; no network call, no API key).
2. Parses the response into the scene intermediate representation, tolerating common LLM quirks (trailing commas, mixed-case keywords, markdown fences wrapped around the JSON, stray prose before or after it).
3. Resolves layouts and constraints into concrete placed geometry (`DESIGN.md` covers the math and the reference-resolution rules).
4. Creates the resulting primitives under a shared top-level layer named `NLGeometry` (created once and reused across every run), with a per-run child layer named `<slug-of-your-prompt>` (a numeric suffix is appended if that name already exists among `NLGeometry`'s children) holding a sublayer per distinguishable role and one Rhino group per layout — a lone standalone object gets its own sublayer too (so it stays inspectable in the Layers panel), but doesn't need a Rhino group since it's already a single selectable thing on its own.
5. Prints any recoverable-quirk warnings (see below), then a one-line summary, e.g. `Created 9 objects on layer NLGeometry::make-a-3x3-grid-of-red-cubes-with-2-unit`.

The slug is the prompt lowercased with runs of non-alphanumeric characters collapsed to single hyphens and capped at 40 characters — deliberately a plain substring cut, not a word-boundary-aware one, so a longer prompt's layer name can end mid-word (as in the example above, cut inside "units"). This is a simplicity trade-off: a smarter truncation is easy to imagine but wasn't worth the extra code for a cosmetic layer-panel label.

If parsing or resolution fails, the command line prints the full diagnostic list instead — error code, source location, and message, in the form `<code> [<severity>] <line>:<col> - <message>` — never a bare "parse failed," and nothing is added to the document. For example, the prompt "Put a cube on top of the table base." (which references a base object the scene never defines) prints:

```
NLGeometry: request rejected.
  NLG205 [Error] 6:61 - Unknown id 'table_base' referenced as reference. Known ids: cube1.
```

If the response parsed and resolved successfully but still carried a recoverable quirk — a duplicate JSON key, say — the command line prints a `Warning: <message>` line for each one before the summary line; the run still completes and places geometry, it just tells you what it silently corrected along the way (last value wins for a duplicate key).

All changes of a run live in one undo record — Ctrl+Z once removes everything the run added.

### The six example prompts

These are the assignment brief's own six example prompts, verified end to end against the shipped fixture set (each is also a fixture's `example_prompt`, so it resolves deterministically):

| Prompt | Result |
|---|---|
| Create a sphere of radius 5 at the origin. | `Created 1 objects on layer NLGeometry::create-a-sphere-of-radius-5-at-the-origi` |
| Make a 3x3 grid of red cubes with 2 units of spacing. | `Created 9 objects on layer NLGeometry::make-a-3x3-grid-of-red-cubes-with-2-unit` |
| Place a cone on top of a cylinder. | `Created 2 objects on layer NLGeometry::place-a-cone-on-top-of-a-cylinder` |
| Arrange 6 spheres in a circle of radius 10, centered on a large flat box. | `Created 7 objects on layer NLGeometry::arrange-6-spheres-in-a-circle-of-radius-` |
| Build a simple table: a wide flat box on top of four vertical cylinders arranged as a grid. | `Created 5 objects on layer NLGeometry::build-a-simple-table-a-wide-flat-box-on-` |
| Stack five cubes of decreasing size on top of a wide base. | `Created 6 objects on layer NLGeometry::stack-five-cubes-of-decreasing-size-on-t` |

## Fixtures (mocked LLM path)

This build ships the mocked-fixtures path from the assignment brief: no API key, no network call, fully deterministic and reproducible. `FixtureLlmClient` loads every `fixtures/*.json` file at startup.

### File structure

Each fixture is one JSON file:

```json
{
  "id": "grid_cubes_on_box",
  "keywords": ["grid", "cube", "box", "3x3"],
  "example_prompt": "Make a 3x3 grid of red cubes with 2 units of spacing.",
  "repair_fixture": null,
  "response": "the raw text an LLM would have produced, exactly as-is"
}
```

| Field | Meaning |
|---|---|
| `id` | Unique fixture identifier; surfaced as `LlmResponse.FixtureId` for traceability. |
| `keywords` | Lowercase words (or short phrases) used to score this fixture against an incoming prompt. |
| `example_prompt` | A prompt this fixture answers well; shown to the user verbatim when no fixture scores above the resolution threshold. |
| `repair_fixture` | The `id` of the fixture served on the one deterministic retry after a syntactic parse failure, or `null` if this fixture has no repair pair. |
| `response` | What `FixtureLlmClient` hands back as `LlmResponse.Text`. |

The outer file is always well-formed JSON and is loaded trusted, with `System.Text.Json`. Only the inner `response` string is treated as untrusted LLM output — it is the one thing that goes through the tolerant Core lexer/parser. Of the four deliberately malformed fixtures, only one (`malformed_unterminated_string`) is syntactically broken JSON; the other three are well-formed JSON that is deliberately wrong in a *semantic* way — an unresolvable id reference, two contradictory constraints, and an explicit `unsupported_request` — so between them the four exercise all four rejection families the spec requires, not just one repeated syntax error.

### Resolution rules

1. Normalize the incoming prompt: lowercase, strip punctuation, split on whitespace, rejoin with single spaces.
2. Score every fixture: for each of its `keywords` that also appears in the normalized prompt, add `1 / (number of fixtures that list that keyword)`. A rare, specific keyword ("radial", "aligned") outweighs a common one ("box", "make") that shows up in many fixtures — this rewards a specific match without a hand-tuned weight table.
3. A multi-word keyword (e.g. `"row beside"`, `"wide flat box"`) matches only as a **contiguous phrase** — the words must appear next to each other and in that order in the normalized prompt, not just individually anywhere in it. This keeps a phrase keyword genuinely more specific than its component words would be separately, but it is a real constraint worth knowing when writing a new fixture's `keywords`: a keyword phrase that a paraphrase might reorder or split up won't match.
4. The highest-scoring fixture wins if its score is `>= 0.5`; otherwise resolution fails with a message listing every fixture's `example_prompt`, so the user can see what phrasing the plugin understands. Ties (equal top score) resolve to whichever fixture file sorts first by filename (ordinal string comparison) — deterministic, though it means fixture file naming has a small, second-order effect on resolution.
5. On the one deterministic retry (the pipeline sets `LlmRequest.PreviousResponse`), `FixtureLlmClient` does not re-score the prompt — it serves the `repair_fixture` of whichever fixture answered the previous call. If that fixture's `repair_fixture` is `null`, the same broken response is served again, and the second syntactic failure becomes the pipeline's final rejection. Three of the four malformed fixtures deliberately have no repair pair, since only a syntactic failure is ever retried in the first place (see DESIGN.md's "Diagnostic Routing" section) — the no-repair-pair path is what demonstrates a clean final rejection.

Exact match and embedding-similarity matching were both considered and rejected for this scoring scheme — see "Fixture resolution scoring" in `DESIGN.md`.

### Adding a fixture

1. Decide on a prompt you want covered and produce a matching `response` (using any LLM you like, or by hand-writing IR JSON that follows the grammar in `DESIGN.md`'s "IR Grammar & Rationale" section).
2. Create `fixtures/<new_id>.json` with all five fields above.
3. Pick 3–6 `keywords` specific to this prompt's intent — avoid generic words ("make", "object") that would dilute every fixture's score, and remember rule 3 above if you reach for a multi-word keyword. Keywords must be content words (they name a geometry/layout/color/number concept — "sphere", "grid", "radius", "beside") — never a bare function word or verb-of-asking ("put", "make", "create", "place", "arrange", "build", "a", "the", "of", "with") and never a bare magnitude/orientation/quality adjective ("small", "large", "flat", "tall", "wide", "big", "long", "horizontal", "vertical", "colored") as a standalone single-word keyword. A rare content word can legitimately summon a fixture from a one-word prompt (typing "zephyr" building a zephyr-themed scene is fine); a bare function or generic-adjective word doing the same is not. If a fixture's natural keywords risk drifting generic, or you need a distinctive tie-breaker, reach for a contiguous phrase pulled verbatim from its own `example_prompt` instead (e.g. `"spheres inside"`, `"cone on top"`, `"tall box"`) — content-anchored multi-word phrases are exempt from the single-word rule.

   `FixtureResolutionHardeningTests.No_fixture_uses_a_bare_stop_word_as_a_standalone_keyword` mechanically enforces one narrower thing than the paragraph above: no fixture's keyword list may contain, as a standalone single-token keyword, any word from that test's embedded list (currently the function/preposition words plus `align`, `top`, `flat`, `small`, `large`, `wide`, `tall`, `row`, `line`, `big`, `long`, `horizontal`, `vertical`, `colored`). It catches a regression of an already-identified word instantly, but it is **not** a general content-vs-generic classifier — a new generic adjective or verb-of-asking not yet on that list will pass the guard silently. Treat the embedded list as a known-bad set, not an exhaustive one: judging a new keyword against the content-word rule above is still the fixture author's (and reviewer's) job.
4. Run the full pipeline against it: `dotnet test tests/NlGeometry.Core.Tests --filter "FullyQualifiedName~FixtureRoundTripTests"` — well-formed fixtures must resolve to a `ResolvedScene` with the expected object/layout/constraint counts; malformed fixtures must produce their intended `Diagnostic` code.
5. Add a row to the coverage table below, and to `fixtures/COVERAGE.md`.

## Fixture coverage

26 fixtures ship in `fixtures/`. Each row's "Matrix cell(s)" column was determined by parsing the fixture's actual `response` field through the real pipeline (`JsonParser` → `SemanticAnalyzer`), not by trusting its `keywords` — a fixture's keywords are a matching aid, not a content summary.

| ID | Keywords | Example prompt | Matrix cell(s) | Repair fixture |
|---|---|---|---|---|
| `sphere_at_origin` | sphere, radius, origin | Create a sphere of radius 5 at the origin. | sphere | — |
| `grid_red_cubes_spacing` | grid, red, cubes, spacing | Make a 3x3 grid of red cubes with 2 units of spacing. | box, grid | — |
| `cone_on_cylinder` | cone, cylinder, cone on top | Place a cone on top of a cylinder. | cylinder, cone, on_top_of | — |
| `sphere_ring_on_box` | spheres, circle, centered | Arrange 6 spheres in a circle of radius 10, centered on a large flat box. | box, sphere, radial, at_center_of, layout+constraint combo | — |
| `simple_table` | table, cylinders, vertical cylinders, wide flat box | Build a simple table: a wide flat box on top of four vertical cylinders arranged as a grid. | box, cylinder, grid, on_top_of, layout+constraint combo | — |
| `stacked_cubes_on_base` | stack, decreasing, base | Stack five cubes of decreasing size on top of a wide base. | box, stacked, on_top_of, layout+constraint combo | — |
| `plane_basic` | plane, flat plane | Create a flat plane 10 by 6 units. | plane | — |
| `linear_row_of_spheres` | spheres, spheres in a row, 5 spheres | Line up 5 spheres in a row with 1 unit of spacing. | sphere, linear | — |
| `box_beside_box` | beside, blue, gray | Put a blue box beside a gray box. | box, beside | — |
| `sphere_inside_box` | inside, sphere, small sphere | Place a small sphere inside a large box. | box, sphere, inside | — |
| `cylinder_aligned_with_box` | cylinder post, marker, post | Align a marker box with a cylinder post on the z axis. | cylinder, box, aligned_with | — |
| `grid_cubes_on_box` | grid, cubes, cubes on top, box | Make a 3x3 grid of cubes on top of a box. | box, grid, on_top_of, layout+constraint combo | — |
| `cone_solo_colored` | cone, green, height | Create a green cone with radius 2 and height 5. | cone | — |
| `cylinder_solo_hex` | cylinder, colored 336699, 336699 | Create a cylinder radius 1.5 height 6 colored #336699. | cylinder | — |
| `radial_cones_no_orient` | cones, orientation | Arrange 8 cones in a circle of radius 6 without orientation. | cone, radial | — |
| `radial_oriented_signs` | rotated, outward, degrees | Arrange 4 boxes in a circle of radius 5, each rotated to face outward, starting at 45 degrees. | box, radial | — |
| `grid_spheres_custom_spacing` | horizontal spacing, vertical spacing | Make a 2x4 grid of spheres with 3 units of horizontal spacing and 1 unit of vertical spacing. | sphere, grid | — |
| `stacked_no_scale` | identical, directly | Stack 4 identical boxes directly on each other. | box, stacked | — |
| `linear_beside_combo` | cylinders, tall box, row beside | Line up 3 cylinders in a row beside a tall box. | cylinder, box, linear, beside, layout+constraint combo | — |
| `inside_layout_combo` | inside, grid, spheres, spheres inside | Put a grid of small spheres inside a large box. | box, sphere, grid, inside, layout+constraint combo | — |
| `aligned_layout_combo` | reference, cones | Align a row of five cones with a reference cylinder on the x axis. | cone, cylinder, linear, aligned_with, layout+constraint combo | — |
| `malformed_unterminated_string` | red, sphere, radius | Create a red sphere with radius 4. | malformed: structurally invalid (NLG102) | `sphere_repair_ok` |
| `sphere_repair_ok` | ball, four | Make a red ball four units in radius. | sphere (also the repair target above) | — |
| `unresolvable_ref_missing_base` | table, base, cube | Put a cube on top of the table base. | malformed: unresolvable reference (NLG205) | — |
| `contradictory_constraints_sphere` | sphere, box b, axis | Place a sphere on top of box a and also align it with box b on the z axis. | malformed: contradictory constraints (NLG303) | — |
| `unsupported_operation_chair` | chair | Build a chair. | malformed: unsupported operation (NLG207) | — |

**Totals:** primitives covered 5/5 (sphere, box, cylinder, cone, plane) · layouts covered 4/4 (linear, grid, radial, stacked) · constraints covered 5/5 (on_top_of, beside, inside, at_center_of, aligned_with) · layout+constraint combos: 7 (minimum 3) · malformed fixtures: 4, one per required family (minimum 4) · total fixtures: 26 (minimum 25). Every column clears the spec's minimum with margin; `tests/NlGeometry.Core.Tests/FixtureCoverageMatrixTests.cs` re-verifies these counts programmatically against the real parser/analyzer rather than this table.
