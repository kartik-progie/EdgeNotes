# EdgeNotes vs Peeky Notes - change tracker

Every difference found by comparing the two apps frame by frame in your screen
recording (28 Nov 2026, 18.6 s: Peeky 0-9.5 s, EdgeNotes 10-17 s).

**How to read this file**

- `[x]` done - EdgeNotes now matches what you asked for
- `[ ]` still to do - not changed yet
- **Keep** - you chose to keep the EdgeNotes way (no change needed)
- **Not asked yet** - a difference you haven't decided on yet

Measurements come from the video pixels. Sizes are in Windows units (1 unit = 2 screen
pixels at your 200% display scaling).

**Progress: 33 done · 0 still open · 5 kept / already the same**

---

## 1. At rest (the pills)

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Pill shape | Chunky capsule 10 × 20 (2:1) | Slim 7 × 22 (about 3:1) | Make like Peeky | 10 × 20 capsule |
| [x] | Pill colours | Bright pastels: mint `#BDEED1`, yellow `#F8E393`, pink `#F5C3D6` | Dimmed/muddy in dark mode | Make like Peeky | Exactly those colours, never dimmed |
| [x] | Strip behind pills | Subtle *lighter* capsule, 22 wide, more padding | Darker than the wallpaper, so invisible; narrower | Make like Peeky | Lighter capsule, 22 wide, 6 padding |
| - | Gap between pills, distance from edge, height on screen | - | Same | Already the same | - |

## 2. Opening the deck (hover)

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Speed | ~150-200 ms to the card fully out | ~350-400 ms | Make like Peeky | ~120-150 ms (measured) |
| [x] | Card for the hovered tab | Comes out together with the tabs, instantly | Came out after the tabs, after a pause | Make like Peeky | Comes out together with the tabs, no pause |
| [x] | Glitch | None | A muddy dark box flashed behind the tabs for one frame | Fix | Gone: the card is solid paper sliding over the tabs; only its text fades in |
| [x] | "+" button | White circle with a dark +, fades in | Dark grey with a light + (dark mode) | Make like Peeky | White with a dark +, both themes |
| - | How the tabs appear | Pills slide and swell into tabs | Pills grow into tabs with a stagger | **Keep** EdgeNotes way | Kept (just quicker) |

## 3. The tabs (deck open)

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Tab ends | Fully rounded (stadium shape) | Rounded-rectangle corners | Make like Peeky | Fully rounded end |
| [x] | Tab height | Shorter: about 62 units visible per tab, barely overlapping | Taller (96) with more overlap | Make like Peeky | 65 tall, 3 overlap (62 visible) |
| [x] | Tab colour | Deeper shade of the note colour (e.g. yellow `#F3D477`) | Same colour as the paper | Make like Peeky | Peeky's deeper shades |
| [x] | Tab label | Darker slate grey, bolder, slightly bigger, letter-spaced | Faint, thin | Make like Peeky | Slate grey, semi-bold, letter-spaced |
| [x] | Hovered tab | Disappears into the card: the card *is* the tab pulled out (accordion: tabs below move down) | Stayed visible and poked out beside the card | Make exactly like Peeky (top priority) | Same: the card comes out in the tab's place, tabs below move down |
| [x] | Mouse cursor | Normal arrow | Hand | Use the normal arrow | Normal arrow on pills, tabs, cards, "+", lists |
| - | Long labels | Cut off hard ("JARVIS C") | Full word or "…" | **Keep** EdgeNotes way | Kept |

## 4. The peek card - layout

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Where it sits | Glued to the screen edge, in the tab's place | Floated beside the tabs | Make like Peeky | Glued to the edge, in the tab's place |
| [x] | Vertical position | Card top = the hovered tab's top | Centred on the tab | Make like Peeky | Card top = tab top |
| [x] | Size | 280 × 195 | 400 × 290 | Make like Peeky | 280 × 195 |
| [x] | Corners | Square on the edge side, rounded (13) on the other side | Rounded on all four | Make like Peeky | Same |
| [x] | Shadow | Almost none (flat paper) | Soft drop shadow | Make like Peeky | No shadow |
| [x] | Title strip | 27 wide, deeper shade, thin darker divider line | No divider line | Make like Peeky | 27 wide, deeper shade, 1-unit divider |
| [x] | Strip label | Darker slate, bolder | Faint | Make like Peeky | Slate, semi-bold, letter-spaced |

## 5. The peek card - text and details

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| - | Handwriting font | Excalifont | Excalifont | Already the same | - |
| - | Text colour | Cool blue-black | Warm brown-black | **Keep** EdgeNotes colour | Kept |
| [x] | Text size and line spacing | ~15.5 size, tight 20-unit lines (6 lines fit) | 17 size, loose 27-unit lines | Make like Peeky | 15.5 size, 20-unit lines, 6 lines fit |
| [x] | Title | Bold sans 14, near-black `#2A2424` | Bold sans 17 | Make like Peeky | Bold sans 14, `#2A2424` |
| [x] | Unticked circle | Small (10), thin | Bigger (12), thicker | Make like Peeky | 10, thin |
| [x] | Ticked item | Thin light ✓, text grey `#6E7064` with strikethrough | Darker ✓, text faded brown | Make like Peeky | Thin light ✓, grey `#6E7064` crossed out |
| [x] | Long notes | Ends on a whole line | Last line sliced in half | Fix | Always ends on a whole line |
| [x] | "edited" footer | Small, soft grey; old dates "16 Nov" | Brownish grey; old dates "Nov 16" | Make like Peeky | Small soft grey; "16 Nov" |
| [x] | Inner padding | Text starts 16 from the edge | More padding plus a wider strip | Make like Peeky | 16 from the edge |
| [x] | Paper colour in dark mode | Stays bright | Dimmed | Make like Peeky | Always bright (cards, pills and the editor) |

## 6. Switching between notes (moving along the tabs)

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Motion | Old card slides back into the edge, new one slides out at its own tab | One card glided up/down while the text cross-faded | Not asked, but came with the "card = tab pulled out" rebuild | Like Peeky: old card slides in, new card slides out at its own tab |
| [x] | Speed | ~100-150 ms | ~190 ms, with ghostly faded text | Same as above | ~100-130 ms, no ghost text |

## 7. Closing (mouse leaves)

| | Item | Peeky Notes | EdgeNotes before | Decision | EdgeNotes now |
|---|---|---|---|---|---|
| [x] | Delay before closing | Almost none (~50 ms) | 300 ms wait | Make like Peeky | 50 ms |
| [x] | Motion | Whole deck quickly fades out | Card slides into the edge while fading; tabs shrink | Make like Peeky | Whole open deck fades out as one piece; pills already back underneath |
| [x] | Total time | ~100 ms | ~500 ms | Make like Peeky | ~100 ms fade (≈150 ms from mouse leaving) |

## 8. Other

| | Item | Peeky Notes | EdgeNotes | Decision |
|---|---|---|---|---|
| - | Full "All notes" window | Big window: sidebar, search, list, editor, licence banner | None by design; Ctrl+Alt+A shows a list on the deck | Kept minimal (your earlier choice) |
| - | Deck on the left edge | Left | Right, temporarily, for this comparison | Move back to the left when you say so (tray: *Move deck to left edge*) |

---

## Change log

### 29 Nov 2026 - "make it like Peeky" round 1
- Measured Peeky's colours and sizes from the recording's pixels (pastels, deeper tab
  shade, card 280 × 195, strip 27, tab spacing 62, text padding 16).
- Pills: 10 × 20 capsules in Peeky's bright colours; lighter faint capsule behind them.
- Tabs: fully rounded ends, 65 tall, Peeky's deeper shades, slate letter-spaced labels;
  long labels still show the full word or "…".
- Peek card rebuilt so each tab carries its own card: hovering pulls the card out of the
  screen edge in the tab's place, and the tabs below move down (accordion), exactly like
  Peeky. The card is flat (no shadow), square on the edge side, with a divider + strip.
- Card text: 15.5 handwriting on 20-unit lines, bold 14 title, small thin circles, thin ✓
  with grey crossed-out text, soft footer, "16 Nov" dates, whole lines only.
- Opening is now ~120-150 ms with the card coming out together with the tabs; the dark
  flash is gone.
- "+" is white with a dark cross; normal arrow cursor everywhere on the deck.
- Note colours are never dimmed in dark mode any more (deck and editor).
- Checked with a no-mouse demo recording on both edges; 45/45 self-tests pass.

### 29 Nov 2026 - closing like Peeky
- Closing delay 300 ms → 50 ms (just enough to ignore a mouse flicking off the edge).
- Closing motion: a snapshot of the open deck is shown on top and fades out in ~100 ms
  while the real deck is already back to pills underneath - the same quick crossfade (with
  the faint "ghost" frames) seen in Peeky. No sliding or shrinking any more.
- The snapshot is taken at half resolution and the fade starts only after it's on screen,
  so the fade is never skipped (an early version vanished in one frame - found by filming).
- The hover area now reaches down to the "+" button, so with the shorter delay, moving onto
  "+" can't accidentally close the deck.
- Measured on film: deck fully gone ~100 ms after the close starts; 45/45 self-tests pass.
