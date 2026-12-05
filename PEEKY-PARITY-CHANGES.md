# EdgeNotes → Peeky Notes Visual Parity Plan

Detailed visual, layout, and animation comparison from [20261129-1046-59.8177745.mp4](testing/20261129-1046-59.8177745.mp4) (`2878×1792`, 30 fps / `33.33 ms` per frame; at 200% Windows scaling `1 dp = 2 px`, with ~2 px clipped on the right edge by screen capture).

In the recording, **Peeky Notes** is on the **left edge** (plus its main window at `00:04`) and **EdgeNotes** is on the **right edge** (plus its standalone editor at `00:12`).

**How to use this document**
- `[ ]` = difference to implement (organized by component and priority).
- Give an AI model or developer instructions like *"Implement Priority 1 and Priority 2 from `PEEKY-PARITY-CHANGES.md`"* or *"Implement everything except Section 6.5"*.
- After editing, verify with:
  - `dotnet build src\EdgeNotes`
  - Debug self-tests: `src\EdgeNotes\bin\Debug\net10.0-windows\win-x64\EdgeNotes.exe --selftest selftest.txt` (or `dotnet run --project src\EdgeNotes -- --selftest selftest.txt`)

---

## Priority Summary

| Priority | Area | Biggest visual win |
|---|---|---|
| **P0** | Card switching & opening/closing animations | Eliminates the `~37 dp` (`74 px`) vertical deck jump on card switches; makes open simultaneous (`~167 ms`) and close a true crossfade (`~133–167 ms`). |
| **P1** | Tabs & peek card geometry | Dashed inset divider (instead of solid full-height), tucked-card tab edges + stepped tab widths, smaller tab corner radius + clean 90° card junctions (no dark triangular notch), hard ~8-char strip truncation (no `...`). |
| **P2** | Fine deck styling & `"+"` button | Subtler rest rail (`+3–4` contrast instead of `+14–15`), thinner `O` / smaller `✓` in checklists, smaller `#6B7380` `"+"` glyph + hand cursor on `"+"`, right-edge card inner margin balance. |
| **P3** | Ink colors & Editor window | Cool slate ink vs warm sepia ink; removing header divider & adding footer divider in editor; borderless unselected color dots + tight selection ring. |

---

## 1. At Rest (Pills & Translucent Rail)

**Files:** `src/EdgeNotes/Theme/Palette.cs`, `src/EdgeNotes/Deck/DeckWindow.xaml`, `src/EdgeNotes/Deck/DeckWindow.xaml.cs`, `src/EdgeNotes/Deck/DeckTab.xaml.cs`

- [ ] **1.1 Soften the translucent rail background (currently ~4× too bright)**
  - **Peeky Notes:** `#191A1F` over `#16151B` wallpaper (`+3–4` RGB steps brighter — barely visible).
  - **EdgeNotes now:** `#201F24`–`#212025` over `#121116` wallpaper (`+14–15` RGB steps brighter — conspicuous grey pill).
  - **Change:** In `Palette.cs` (`Palette.Rail`, line 83), reduce `Color.FromArgb(0x10, 0xFF, 0xFF, 0xFF)` down to around `0x04`–`0x06` alpha (`Color.FromArgb(0x05, 0xFF, 0xFF, 0xFF)`), and verify over dark wallpaper.

- [ ] **1.2 Widen rail & adjust rail padding**
  - **Peeky Notes:** Rail width `48 px` (`24 dp`), `6 px` (`3 dp`) from screen edge, `14 px` (`7 dp`) horizontal padding around the `10 dp` pills, `13–14 px` (`6.5–7 dp`) top/bottom padding.
  - **EdgeNotes now:** `RailWidth = 22` (`44 px`), `RailInset = 4` (`8 px`), `RailPadding = 6` (`12 px`).
  - **Change:** In `DeckMetrics` (`DeckTab.xaml.cs` lines 25–27) and `DeckWindow.xaml` (`Rail`, lines 48–52), update to `RailWidth = 24`, `RailInset = 3`, `RailPadding = 7` (keeping `CornerRadius = 12`).

- [ ] **1.3 Fine-tune resting pill colors (minor shade drift)**
  - **Peeky Notes measured:** Mint `#BFEDD1`, Yellow `#F8E392`, Pink `#F6C3D6`.
  - **EdgeNotes measured in video:** Mint `#C2F6D2` / `#BCEEC9`, Yellow `#F6E698`, Pink `#F1BDD4` / `#EFB9D1` (even though `Palette.cs` defines `#BDEED1`, `#F8E393`, `#F5C3D6`).
  - **Change:** Re-check final rendered sRGB pixels of `Palette.PaperColors` (`Palette.cs` lines 20–25) against Peeky's exact rendered colors (`#BFEDD1`, `#F8E392`, `#F6C3D6`) if hardware rendering / color profile shifts them.

---

## 2. Tabs (Open Deck)

**Files:** `src/EdgeNotes/Deck/DeckTab.xaml`, `src/EdgeNotes/Deck/DeckTab.xaml.cs`, `src/EdgeNotes/Deck/DeckWindow.xaml.cs`, `src/EdgeNotes/Theme/Palette.cs`

- [ ] **2.1 Make collapsed tabs look like tucked-in cards (paper edge + dashed line visible)**
  - **Peeky Notes:** Collapsed lower tabs visibly show `1.5–4 dp` (`3–8 px`) of the light paper color + the dashed perforation line on the screen-edge side of the deeper-colored title strip (`UPCOMING` shows ~3 px light yellow + dashes; `AFTER MA` shows ~7–8 px light pink + dashes).
  - **EdgeNotes now:** `DeckTab.xaml` (`Paper`) is a single solid deeper-shade `Border` with no light-paper edge or divider visible.
  - **Change:** Give each collapsed `DeckTab` (or its `Paper` layout) a light-paper inner section + dashed divider on the screen-edge side, positioned so the strip + a tiny `1.5–4 dp` sliver of paper peeks out from the screen edge (or render each tab as a tucked mini-strip+paper edge matching the card structure).

- [ ] **2.2 Step / cascade tab widths down the stack**
  - **Peeky Notes:** Tab widths increase slightly with row index (`~2–2.5 dp` / `4–5 px` per step):
    - Index 0 (`JARVIS C`): `52 px` (`26 dp`)
    - Index 1 (`UPCOMING`): `56–57 px` (`28–28.5 dp`)
    - Index 2 (`AFTER MA`): `61 px` (`30.5 dp`)
  - **EdgeNotes now:** All tabs are a uniform `TabWidth = 30` (`60 px`, `58 px` visible in 2 px clipped video).
  - **Change:** Replace uniform `TabWidth = 30` with a base width `26` (`52 px`) on index 0 + `2.2` (`~4.5 px`) per `_index` (capped reasonably if 6–8 tabs are shown, or matching the `~2 dp` cascade across visible tabs).

- [ ] **2.3 Match tab height, overlap, corner radius & eliminate the dark triangular notch**
  - **Peeky Notes:**
    - Tabs are `~72 dp` (`144 px`) tall with `~16 dp` (`31–32 px`) overlap (`~56 dp` / `112 px` visible step between adjacent collapsed tabs).
    - Outer tab corner radius is **smaller (`~10–12 dp` / `20–24 px`)**, leaving a **flat horizontal edge** near the screen before curving — NOT a full `Width / 2` semicircle.
    - When a card is open (`Jarvis` or `Upcomings`), adjacent tabs above and below tuck **behind** the open card (`Panel.ZIndex` of open card higher than neighbors, with tabs extending slightly under the card bounds) so their straight vertical edges meet the card at **clean 90° T-junctions** with **zero dark triangular notch** (only the bottom-most open card `after majors` shows a small ~18 px curve above it where `UPCOMING` sits).
  - **EdgeNotes now:**
    - `TabHeight = 65` (`130 px`), `TabOverlap = 3` (`6 px`), `TabCorner = TabWidth / 2 = 15` (`30 px` full semicircle).
    - Because the tab immediately above an open card sits flush (`3 dp` overlap) with a `15 dp` semicircular end against a square-edged card top, a **large ~28 px dark triangular notch** appears at the top-edge junction (`WELCO...` above `Today`, `TODAY` above `Ideas`, `IDEAS` above `ASJFAS...`).
  - **Change:**
    - Update `DeckMetrics`: `TabHeight ≈ 72`, `TabOverlap ≈ 16`, `TabCorner ≈ 11` (no longer `TabWidth / 2`).
    - Ensure the active `DeckTab` (when `IsOpen`) has higher Z-index (`Panel.SetZIndex(this, 50)`) and its `PeekCard` overlaps the neighboring tabs cleanly (`~7 px` / `3.5 dp` vertical inset/overlap as measured in Peeky: card `y=[252..643]` vs tab 0 top `259` and card `y=[516..907]` vs tab 2 bottom `901`), eliminating the dark notch.

- [ ] **2.4 Hard-cut tab & strip labels at ~8 characters with NO `"..."` ellipsis**
  - *(Note: `DECK-CHANGES.md` previously kept `"..."` by choice; implement this for exact visual parity.)*
  - **Peeky Notes:** Labels are uppercase, letter-spaced, and **hard-truncated to a short fixed length (~8 chars, e.g. `UPCOMING`, `JARVIS C`, `AFTER MA`) with NO `...` ellipsis**, and the **exact same short string** appears on both the collapsed tab AND the open card's vertical title strip (`AFTER MA` centered in the card strip).
  - **EdgeNotes now:** Uses `TextTrimming="CharacterEllipsis"` on both `DeckTab.TitleText` and `PeekCard.StripTitle`, producing `WELCO...`, `UNTI...`, and on long cards letting the strip text run nearly the entire height of the card (`ASJFASLKHGDKLHGSDKLF...`).
  - **Change:** Replace `TextTrimming="CharacterEllipsis"` on `DeckTab.TitleText` (`DeckTab.xaml` line 36) and `PeekCard.StripTitle` (`PeekCard.xaml` line 65) with a shared helper (e.g. `Tracking.TruncateLabel(Note.DisplayTitle, maxChars: 8)` before/after `ToUpperInvariant()`, or hard `ClipToBounds` at fixed strip text max height `~52 dp` with `TextTrimming="None"`), so long titles look clean and centered on the card strip just like Peeky (`JARVIS C` for `Jarvis Ctrl+Alt+J`).

- [x] **2.5 Tune tab overlap shadow**
  - **Peeky Notes:** Subtle dark shadow/edge contrast where a lower tab overlaps the tab above it (`zoom_peeky_topjunction.png` & `zoom_peeky_tabs.png`), while the open card has only a crisp ~1 px anti-aliased border.
  - **EdgeNotes now:** `DeckTab.xaml` (`Shadow`) casts `Direction="90" ShadowDepth="1" BlurRadius="6" Opacity="0.12"` downward from upper tabs onto lower tabs.
  - **Change:** Re-evaluate stacking Z-order (in Peeky, lower tabs can sit over upper tabs with `Direction="90"`/`270"` soft `Opacity ~0.08–0.10`, `BlurRadius="4"`) so inter-tab borders match Peeky's subtle overlap shading.

---

## 3. Peek Card Layout, Perforation & Typography

**Files:** `src/EdgeNotes/Deck/PeekCard.xaml`, `src/EdgeNotes/Deck/PeekCard.xaml.cs`, `src/EdgeNotes/Theme/Palette.cs`, `src/EdgeNotes/Text/NoteFormat.cs`

- [ ] **3.1 Replace the solid full-height divider with Peeky's inset vertical DASHED perforation line**
  - **Peeky Notes:** Vertical dashed line (`~7–8 px` / `3.5–4 dp` dash, `~2–3 px` / `1–1.5 dp` gap, repeating every `10 px` / `5 dp`, ~1 dp / `2 px` wide), with **top inset `21 px` (`10.5 dp`) and bottom inset `20 px` (`10 dp`)** so it does not touch the top/bottom borders of the card.
  - **EdgeNotes now:** `<Border x:Name="Divider" Grid.Column="1" />` (`PeekCard.xaml` line 58) is a solid `1 dp` vertical bar running all the way from top edge to bottom edge (`0` inset).
  - **Change:** Replace `<Border x:Name="Divider" .../>` with a `<Line>` or `<Rectangle>` using `StrokeDashArray="3.5, 1.5"` (or `"4, 1.5"`), `StrokeThickness="1"`, `Margin="0,10.5,0,10"`, `VerticalAlignment="Stretch"`, `Y1="0" Y2="1" Stretch="Fill"` (or a `DrawingBrush` vertical 5 dp tile) colored with `Palette.DividerBrush(note.Color)`.

- [ ] **3.2 Match card inner padding & fix right-edge margin asymmetry**
  - **Peeky Notes (left edge):** Title and body start `27 px` (`13.5 dp`) from the screen edge and `36 px` (`18 dp`) from the card top; footer sits `25 px` (`12.5 dp`) from the card bottom (`ContentGrid` bottom margin).
  - **EdgeNotes now:** `ContentGrid.Margin` (`PeekCard.xaml.cs` line 70) is `left ? (16, 12, 10, 9) : (10, 12, 16, 9)` — which puts `16 dp` (`32 px`) on the screen-edge side and only `10 dp` (`20 px`) next to the divider on the right edge, while title top measures `33 px` (`16.5 dp`) and footer bottom padding measures `23 px` (`11.5 dp`).
  - **Change:** Adjust `ContentGrid.Margin` to `left ? (14, 14, 12, 11) : (12, 14, 14, 11)` (verify exact rendered pixels on both edges so title cap starts ~18 dp from top, ~13.5–14 dp from screen edge, and footer sits ~12.5 dp from bottom).

- [ ] **3.3 Shrink and lighten checklist circles (`O`) and checkmarks (`✓`)**
  - **Peeky Notes:**
    - Unticked circle `O`: delicate thin **`~0.6–0.75 dp` (`~1.2–1.5 px`)** stroke in cool muted dark slate.
    - Ticked `✓`: small, crisp, sharp-angled **`~6×5 dp` (`~11–12×9–10 px`)** checkmark with thin **`~0.75–0.85 dp`** stroke in cool grey (`~#70767E`), paired with a thin strikethrough line.
  - **EdgeNotes now (`PeekCard.xaml.cs` lines 26, 197–220):**
    - Unticked `O`: `10×10 dp` with heavy `StrokeThickness="1.1"` (`2.2 px`) in dark `#2E2A24` (looks thicker than the handwriting strokes).
    - Ticked `✓`: `10×10 dp` (`20×20 px` — nearly 2× larger than Peeky's) with `StrokeThickness="1.2"` and rounded caps in `#6E7064` / `TickInk`.
  - **Change:**
    - Reduce `Circle()` `StrokeThickness` from `1.1` to `0.7` (keeping `Width = Height = 10` or `9.5`, softened ink).
    - Scale down `TickMark()` path/size from `10×10 dp` to `6×5 dp` (centered in the `10 dp` marker slot so text alignment stays exact), reduce `StrokeThickness` from `1.2` to `0.85`, use sharper/flat caps or smaller `PenLineCap`, and lighten `DoneText` / `TickInk` to cool slate grey (`~#6E747C`).

- [x] **3.4 Switch title & body ink from warm brown-black to Peeky's cool charcoal/slate**
  - *(Note: `DECK-CHANGES.md` previously kept warm brown-black; include this for 1:1 visual parity.)*
  - **Peeky Notes:** Cool dark charcoal/slate (`~#282D35`) for card titles and Excalifont body text, cool grey (`~#6E747C`) for ticked text and footer.
  - **EdgeNotes now (`Palette.cs` lines 56–74):** Warm `#2A2424` (title), `#2E2A24` (body), `#6E7064` (ticked text).
  - **Change:** Update `Palette.Ink`, `Palette.TitleInk`, `Palette.DoneText`, `Palette.TickInk`, `Palette.FooterInk` to cool slate/charcoal tones (`#282D35` / `#6E747C`).

- [x] **3.5 Fine-tune deeper strip colors**
  - **Peeky Notes measured:** Mint `#AAE3C0`, Yellow `#F3D477`, Pink `#EEAEC6`.
  - **EdgeNotes measured in video:** Mint `#A6D9BA`, Yellow `#EFD87B`.
  - **Change:** Update `Palette.DeepColors` (`Palette.cs` lines 34–38): `[NoteColor.Mint] = #AAE3C0`, `[NoteColor.Pink] = #EEAEC6` (and check `#F3D477` Yellow rendering).

- [ ] **3.6 Optional / behavioral: literal `- ` vs. auto-bullet `•` on cards**
  - **Peeky Notes:** Notes typed with `- text` (not converted via the bullet toolbar button) render literally with `- ` in Excalifont on the peek card (`after majors`, `Jarvis`).
  - **EdgeNotes now:** `NoteFormat` parses any `- ` line into a solid `•` bullet (`Ideas`).
  - **Decision needed:** Keep EdgeNotes' `•` auto-bullets (cleaner formatting) or only render `•` for explicit bullet markers.

---

## 4. Animations & Vertical Stability (Opening, Switching, Closing)

**Files:** `src/EdgeNotes/Deck/DeckWindow.xaml`, `src/EdgeNotes/Deck/DeckWindow.xaml.cs`, `src/EdgeNotes/Deck/DeckTab.xaml.cs`, `src/EdgeNotes/Deck/PeekCard.xaml.cs`

- [ ] **4.1 Eliminate the `~37 dp` (`74 px`) vertical jump when switching between cards (HIGH PRIORITY)**
  - **Peeky Notes (`L_17267–17500`, `L_18100–18733`):** **Zero vertical jumping.** The top of the deck (`y = 259 px`, shifting only `7 px` to `252 px` when card 0 opens) and the `"+"` button (`y = 933 px`) stay locked in place across every single animation frame while switching cards.
  - **EdgeNotes now (`R_08233–08533`):** `DeckArea` (`DeckWindow.xaml` line 41) uses `VerticalAlignment="Center"`. When `OpenCard()` calls `_openTab?.CloseCard()` (`EaseIn 130 ms`) and `tab.OpenCard()` (`EaseOut 160 ms`) simultaneously, the incoming `CardHost` grows faster than the outgoing `CardHost` shrinks, temporarily adding ~`74 px` (`37 dp`) to total height (`8300–8333 ms`), throwing the top tab `73 px` upward (`113→40→114`) and the `"+"` button `74 px` downward (`912→986→910`).
  - **Change:**
    - Pin the expanded deck inside a fixed-height container (or drive tab offsets/card height handoff with **matched complementary easing/progress** on a shared `CompositionTarget.Rendering` / `Storyboard` clock so `oldCardHost.Height + newCardHost.Height` stays constant at `PeekCard.CardHeight + TabStep`, and never exceeds the single-card open deck height).
    - Also anchor the `"+"` button to the **fixed expanded bottom** rather than letting it ride up/down on a dynamically flexing `StackPanel`.

- [ ] **4.2 Make opening simultaneous (`~167 ms`) instead of 2-stage (`200–233 ms`)**
  - **Peeky Notes (`16700→16867 ms`):** On frame 1 (`16733 ms`), pills crossfade out while tabs slide out AND the hovered card **immediately unfolds/slides out from the edge together with the tabs** (its text fades in smoothly as the paper widens). The `"+"` button fades in near the end of the open directly at its final bottom Y coordinate.
  - **EdgeNotes now (`20000→20200 ms`, `7033→7367 ms`):** First, all tabs pop out into collapsed tabs (`20033–20067 ms`) with no card at all; only `~67–133 ms` later does the hovered card begin opening (`20100 ms`), while the `"+"` button appears early as a grey ghost right under the collapsed tabs and slides downward as the card pushes tabs down.
  - **Change:**
    - Investigate why `Zone_MouseEnter` triggers tab expansion before `Paper.MouseEnter` opens the card (or why `Dispatcher.BeginInvoke(ShowPending, DispatcherPriority.Input)` in `DeckWindow.xaml.cs` line 425 / hover hit-testing delays `OpenCard()` by 2–4 frames when the cursor enters `DeckArea` padding or pills!). Hit-test the closest pill immediately inside `Zone_MouseEnter` if `hoveredTab` hasn't fired yet, so `OpenCard()` starts on the **exact same tick** as `SetExpanded(true)`.
    - Start `PlusButton` opacity fade with a short `~60–80 ms` begin-time delay and place it at its final expanded Y coordinate so it doesn't visibly drop downward mid-open.

- [ ] **4.3 Match Peeky's smooth crossfade close (`~133–167 ms`)**
  - **Peeky Notes (`19100→19267 ms`):** Smooth 4–5 frame crossfade where the open deck (`tabs + card + +`) fades down (`100% → 45% → 18% → 0%`) while the rest pills and rail simultaneously fade **in** underneath (`0% → 50% → 90% → 100%`).
  - **EdgeNotes now (`DeckWindow.xaml.cs` `FadeClose()`, lines 367–405):** Sets expanded state off immediately (`SetExpanded(false, instant: true)`), snapping the bright pills back at **100% opacity instantaneously**, then fades `Ghost` over `110 ms` (~2 frames in video), causing the bright pills to shine straight through the translucent fading card (`22267 ms`, `22300 ms`).
  - **Change:**
    - Keep the pills/rail starting at `Opacity = 0` when `FadeClose()` hides the open controls, and animate pills/rail `Opacity: 0 → 1` over `140–150 ms` *while* `Ghost` fades `1 → 0` over `140–150 ms`. This produces Peeky's clean crossfade without the abrupt bright-pill pop-through.

---

## 5. `"+"` Button

**Files:** `src/EdgeNotes/Deck/DeckWindow.xaml`, `src/EdgeNotes/Deck/DeckWindow.xaml.cs`, `src/EdgeNotes/Theme/Palette.cs`

- [ ] **5.1 Shrink and lighten the `"+"` glyph inside the white circle**
  - **Peeky Notes:** Circle is `54–55 px` (`~27–28 dp`), `1–2 px` (`0.5–1 dp`) from edge; the `+` cross inside is **`15×16 px` (`~7.5×8 dp`)**, `~2 px` (`1 dp`) thin stroke, square line caps, slate grey **`#6B7380`**.
  - **EdgeNotes now (`DeckWindow.xaml` lines 112–116, `Palette.cs` line 87):** Circle is `28 dp`, `1 dp` from edge; `PlusGlyph` is `M0,5.5 H11 M5.5,0 V11` (`11×11 dp` + `1.6 dp` stroke = **`26×26 px`**, ~1.7× larger!), round line caps, warm dark `#3A3630` (`#3C3837` rendered).
  - **Change:** Change `PlusGlyph` to `Data="M0,4 H8 M4,0 V8"`, `StrokeThickness="1.0"`, `StrokeStartLineCap="Flat" StrokeEndLineCap="Flat"`, and set `Palette.PlusInk` to `#6B7380`.

- [ ] **5.2 Tighten `"+"` gap below bottom tab**
  - **Peeky Notes:** `32 px` (`16 dp`) below bottom tab (`26 px` / `13 dp` below open bottom card).
  - **EdgeNotes now:** `PlusGap = 18` (`38 px` measured below bottom tab).
  - **Change:** Set `DeckMetrics.PlusGap = 16` (`DeckTab.xaml.cs` line 48).

- [ ] **5.3 Show pointing-hand cursor on `"+"` button**
  - **Peeky Notes:** Normal arrow cursor on tabs/cards (`L_02000`, `L_02400`, `L_17500`), **pointing hand cursor when hovering `"+"`** (`L_02833`, `L_03367`).
  - **EdgeNotes now:** Arrow cursor everywhere, including `"+"` (`R_11100`, `f_12000`).
  - **Change:** Add `Cursor="Hand"` on `PlusButton` in `DeckWindow.xaml` (keep default arrow cursor on `DeckTab` and `PeekCard`).

---

## 6. Editor Window Visual Details (`00:04` vs `00:12`)

**Files:** `src/EdgeNotes/Editor/EditorWindow.xaml`, `src/EdgeNotes/Editor/EditorWindow.xaml.cs`, `src/EdgeNotes/App.xaml`

*(Note: Architecturally, Peeky embeds its editor inside a `1146.5×750 dp` dark 3-pane manager window whereas EdgeNotes uses a standalone `520×460 dp` / `640×460 dp` pastel floating window. Changes `6.1`–`6.4` align EdgeNotes' pastel editor card with Peeky's pastel editor surface while keeping EdgeNotes' lightweight floating-window workflow; `6.5` is an optional layout choice.)*

- [ ] **6.1 Remove the horizontal divider line below the editor header**
  - **Peeky Notes (`f_04500.png`):** Clean pastel paper below `Title` and `edited 16 Nov` with **no horizontal divider rule**.
  - **EdgeNotes now:** `<Border Grid.Row="1" Height="1" Background="#1C000000" Margin="0,10,0,10" />` (`EditorWindow.xaml` line 117).
  - **Change:** Remove that `<Border>` (or keep `Margin="0,8,0,0"` spacing without a visible line).

- [ ] **6.2 Add a subtle horizontal divider line above the footer row**
  - **Peeky Notes:** Has a subtle `1 px` horizontal divider line *between* the formatting toolbar (`B I U S ...`) and the bottom metadata/color-dot row.
  - **EdgeNotes now:** No horizontal divider between `Grid.Row="3"` (toolbar) and `Grid.Row="4"` (color dots + buttons).
  - **Change:** Add a `1 px` `#18000000` `<Border>` row between the formatting toolbar and the bottom color/actions row.

- [ ] **6.3 Soften toolbar icon ink & match Peeky's list/link glyphs**
  - **Peeky Notes:** Muted slate-grey toolbar icons (`~#6B7380` / ~45–50% slate), numbered-list icon shows stacked **`1` and `2`** beside horizontal lines, and link icon is a **diagonal** chain link.
  - **EdgeNotes now (`App.xaml` line 15, `EditorWindow.xaml` lines 164–176):** Darker `#B32E2A24` (`ToolInk`), `1.` beside 3 horizontal lines for `NumberButton`, horizontal Segoe MDL2/Fluent link glyph (`&#xE71B;`).
  - **Change:** Soften `ToolInk` (`App.xaml`), draw a crisp vector `Path` diagonal link icon and stacked `1`/`2` numbered-list icon in `EditorWindow.xaml`.

- [ ] **6.4 Match Peeky's borderless color dots & tight single-ring selection**
  - **Peeky Notes:** Unselected color dots are **pure borderless pastel circles** (no dark outline). The selected dot has a **single thin slate selection ring hugging the dot**.
  - **EdgeNotes now (`EditorWindow.xaml.cs` lines 266–294, 314–322):** Every unselected dot has `Stroke="#40000000" StrokeThickness="1"`, and the selected dot uses an outer `22×22` `Border` with `BorderThickness="1.6"` in dark `Palette.Ink`, creating a bold double-ring halo.
  - **Change:** Set unselected dot `Stroke = null` (`StrokeThickness = 0`), and render the selected state as a subtle single `~1.2 dp` slate ring (`#783A4248` or `Palette.LabelInk`) closely hugging the swatch (`16–18 dp` container around a `14 dp` dot). *(Optional: reorder `NoteColor` palette sequence if you also want Peeky's exact swatch order: Blue, Mint, Lavender, Yellow, Pink, Peach/Grey, Sky, Aqua.)*

- [ ] **6.5 Optional / Layout choice: Editor header buttons vs. footer actions**
  - **Peeky Notes:** Keeps `Created 16 Nov 2026 · Updated 16 Nov` on bottom-left and color dots on bottom-right, placing Pop-out / Undo / Pin-to-deck / Delete icons in the dark frame above the card (and no `Delete` / `Mark complete` / `Close` text buttons inside the paper).
  - **EdgeNotes now:** Keeps Pin / Minimize / Close icons in the top-right header, color dots on bottom-left, and `Delete` / `Mark complete` / `Close` text buttons on bottom-right (`Note.CreatedUtc` is already stored in `Models/Note.cs` line 44 if you ever want to display `Created ... · Updated ...`).
  - **Decision needed:** Decide whether to keep EdgeNotes' bottom-right `Delete / Mark complete / Close` controls (practical for a standalone card with no parent window) or move them into top-right icons to mirror Peeky's editor card strictly.

---

## 7. Already Matching (No Changes Needed)

Verified directly in the video frames:
- **Pill dimensions & spacing:** `10×20 dp` (`20×40 px`) capsules, `8 dp` (`16 px`) vertical gap.
- **Peek card footprint & outer corners:** `280×195–196 dp` (`558–560×390–392 px`), square on screen-edge side, `~12–13 dp` (`24–26 px`) rounded on inner corners, flat (no external drop shadow).
- **Card text metrics:** Bold sans `14` title, Excalifont `15.5` on `20 dp` line height fitting 6 whole lines cleanly without half-cut lines, `"16 Nov"` date format.
- **`"+"` container:** `27–28 dp` (`54–55 px`) solid white circle positioned `~1 dp` from the screen edge.
- **Blue paper shade:** `#C4DEF5` (Peeky) vs `#C2DAF2` (EdgeNotes) — virtually indistinguishable.
- **Deck side & note count:** In the video, Peeky sits on the left with 3 notes and EdgeNotes sits on the right with 4–5 notes; EdgeNotes already supports the left edge via the tray menu (`Move deck to left edge`).
