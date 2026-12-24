# SideCompare

**Project website:** [English](https://suboy1219.github.io/suboy/en/tools/side-compare/) · [简体中文](https://suboy1219.github.io/suboy/tools/side-compare/)

[简体中文](README.md) | English

A two-pane folder comparison tool for Windows, with an interaction model inspired by Beyond Compare's Folder Compare view: pick a folder on the left and one on the right, scan them recursively, and show the results aligned row by row. The focus is on making comparison fast and accurate.

![Platform](https://img.shields.io/badge/platform-Windows-2563EB) ![.NET](https://img.shields.io/badge/.NET-10-512BD4) ![UI](https://img.shields.io/badge/UI-WPF-0B5CAD)

## Screenshots

All screenshots below are captured from the running app using the demo data in this repository or synthetic demo data.

![Folder comparison: aligned file trees with red, green and amber difference highlights](docs/images/directory-diff.png)

*Folder comparison: left-only, right-only and changed files are aligned row by row; folders expand and collapse in place.*

![File comparison: aligned lines, word-level highlights, difference navigation and copy arrows](docs/images/file-diff.png)

*File comparison: jumps to the first difference on open, marks every difference on both scrollbars, and copies the current block to the other side with the arrow buttons.*

![Binary comparison: read-only hex view with offsets, ASCII preview and highlighted differing bytes](docs/images/binary-hex-diff.png)

*Binary comparison: 16-byte rows with offsets and ASCII, per-byte difference highlights, and F7 / Shift+F7 navigation between difference blocks.*

![Color settings: customizable folder state colors and inline highlights](docs/images/color-settings.png)

*Appearance settings: folder state colors, markers and inline highlight colors are customizable with a live preview.*

## Why C# + WPF

- Native Windows controls: fast startup and low memory use without an Electron or browser shell.
- `ListBox` UI virtualization keeps folder trees with tens of thousands of rows scrolling smoothly.
- Direct access to Win32 file APIs and parallel I/O; byte comparison needs no cross-process overhead.
- Single-file publishing produces one exe, so target machines do not need a separate .NET installation.

The diff engine uses Myers O(ND) with linear-space bisection. For text, each line is first mapped to an integer ID, so the comparison runs on integer sequences instead of repeatedly comparing strings. Changed lines are then refined at word/character level, with CJK text split per character. The hex preview uses the same engine with 16-byte blocks as its comparison unit.

## Features

- Recursively scans both folders, pairs entries by name, and aligns them row by row.
- Folders sort before files and can be expanded or collapsed; expansion state survives refreshes.
- Four states: same, content differs, left-only and right-only.
- Toolbar toggle between Show differences (hide identical entries) and Show all (full tree).
- The filtered-items button lists dot-prefixed entries, version-control folders and cache folders skipped during the scan and can copy their paths; files skipped by type are counted but not listed individually.
- File/folder exclusion rules can be edited or deleted from the filtered-items window; saving re-runs the comparison automatically.
- Rule names support `*` and `?` wildcards. The default `.*` rule can also be deleted; dot-prefixed entries then participate in the comparison again.
- Every filtered row offers Restore, Edit rule and Delete rule. Restoring brings a misclassified entry back for that folder pair; deleting asks for confirmation and applies to every matching entry.
- Restored entries are remembered per left/right folder pair; Clear restored undoes all of them and re-runs the comparison.
- Comparison types: built-in All files and Code & text, plus named custom groups (for example `C#`) with their own suffix lists.
- By default, skips dot-prefixed files and folders (`.*`, such as `.github`, `.idea`, `.vscode` and `.gitignore`), plus version-control and build-cache folders: `.svn`, `_svn`, `.git`, `.hg`, `.bzr`, `CVS`, `Library` and `Temp`. `Library` and `Temp` are skipped only at a Unity project root (a sibling `Assets` folder exists).
- Every non-empty file with the same size is read in full and compared byte by byte; modification times are not used.
- Swap sides, expand all and collapse all.
- Double-click a file present on both sides (or select it and press Enter) to open the line diff:
  - jumps to the first difference on open;
  - colored ticks on both scrollbars mark every difference;
  - the toolbar shows the current difference index / total and updates the active difference and copy buttons as you scroll or jump;
  - Previous / Next difference navigation wraps around at the first and last differences;
  - the arrow buttons between the panes copy the current difference block into the other editor (`Alt+←` / `Alt+→`); they never write to disk directly;
  - line numbers stay aligned;
  - inline word-level highlights;
  - both panes are real text editors: type, delete, paste, cut and undo/redo (`Ctrl+Z` / `Ctrl+Y`) freely; drag to select, double-click a word, triple-click a line, Shift+click to extend and use `Ctrl+A` to select all; the context menu offers Cut, Copy, Paste, Select all, Undo and Redo;
  - edits recompute the diff and highlights automatically; unsaved sides show `*` in the title and a Save button. Press `Ctrl+S` to save the active side (or the other side when the active one is clean). Saving preserves the original encoding, BOM and newline style; switching files, swapping sides, dropping new files or closing the window prompts to save / discard / cancel;
  - each pane has its own search bar: click the search button in the pane header or press `Ctrl+F`, and matches highlight as you type with the current match selected; `Enter` / `Shift+Enter` or `F3` / `Shift+F3` wrap through matches;
  - ignore whitespace and ignore case;
  - F7 / Shift+F7 cycle through differences;
  - Esc closes an open search bar first; with no search bar open it closes the file comparison window;
  - encoding detection for UTF-8 (with or without BOM), UTF-16, GB18030 and more.
- Binary files (including a binary file compared with a text file) open in a read-only hexadecimal view: 16 bytes per row with file offsets, ASCII preview and per-byte highlights on each side. Files larger than 4 MB preview the area around the first difference. Hex text can also be selected, copied and searched.
- Native Windows context menus for files and folders in both the folder and file comparison views (Open, Open with, Copy, Properties and so on).
- Path input and drag-and-drop; a recent-folder dropdown on each side with separate histories.
- Selecting or dropping a folder does not start a scan. Click Compare (or press F5 / Enter) to begin.
- Status bar progress: scanned folder count during the scan, then percentage and completed/total during file comparison.
- The status bar has an Auto / Full speed switch. Auto reads with a single worker and 64 KB buffers, and limits total reads from both sides to about 32 MB/s so the rest of the system stays responsive. Full uses twice the logical core count (up to 32) with 1 MB read buffers to push CPU and disk usage harder. Switching takes effect immediately, even during a running comparison.
- Custom colors for folder states and inline highlights, persisted across restarts.
- Toolbar switch between Light and Dark themes; windows, dialogs and menus update together, and each theme keeps its own saved custom palette.
- Remembers recent folders, window size, speed mode and toggle states.
- Status bar shows left-only, right-only, changed, same, elapsed time and read-error counts.

## Color legend

| Display | Meaning |
| --- | --- |
| Red | Exists only on the left |
| Green | Exists only on the right |
| Amber | Exists on both sides, but size or content differs |
| Hatched fill | No counterpart on the other side |

All of these colors can be changed from the Color… button in the toolbar:

- `Same` background
- `Left only` background and marker color
- `Right only` background and marker color
- `Different` background and marker color
- Inline `Deleted highlight` and `Added highlight`

Click a swatch to pick from 24 presets, or type `#RRGGBB` directly. The window previews changes live. Reset restores the defaults for the current theme; Save applies the colors immediately and writes `%APPDATA%\SideCompare\settings.json`, so they survive restarts. Light and Dark themes keep separate palettes, applied automatically when you switch themes.

## Comparison rules

1. Skip dot-prefixed files and folders first (the default `.*` rule), then version-control and build-cache folders (`.svn`, `_svn`, `.git`, `.hg`, `.bzr`, `CVS`, `Library`, `Temp`). They are not enumerated, recursed into or counted. `Library` / `Temp` match only at a Unity project root to avoid skipping same-named folders under `Assets`.
2. Filter files by the selected comparison type. Files outside the suffix list are not scanned, shown or counted.
3. Pair folders and files by name, case-insensitively (Windows semantics).
4. Within a level, folders sort before files.
5. Files with different sizes are immediately marked as different.
6. For equal sizes:
   - always compare byte by byte as a stream; only a full match counts as same;
   - modification time is ignored, so a same-size, same-time file with changed content is still detected.
7. Zero-byte files count as same.
8. A folder's state is aggregated from its children: any differing child marks the folder as different.
9. Content comparison uses controlled I/O: Auto runs a single reader with 64 KB buffers and throttles total reads from both sides to about 32 MB/s; Full uses `min(CPU cores × 2, 32)` workers with 1 MB read buffers.

## File type filtering

The Comparison type dropdown contains the built-in All files and Code & text entries, custom groups, and a final + New type… item. The default suffix list for Code & text is:

```text
*.cs;*.lua;*.js;*.ts;*.tsx;*.jsx;*.vue;*.json;*.xml;*.txt;*.md;*.h;*.hpp;*.c;*.cc;*.cpp;*.hlsl;*.shader;*.cginc;*.uss;*.uxml;*.asmdef;*.yaml;*.yml;*.ini;*.cfg;*.conf;*.csv;*.sql;*.py;*.java;*.go;*.rs;*.php;*.bat;*.cmd;*.ps1;*.sh;*.html;*.css;*.scss;*.less
```

- Matching is case-insensitive; `*.cs`, `.cs` and `cs` are equivalent. Multi-part suffixes such as `*.tar.gz` are supported.
- Selecting All files disables suffix filtering.
- Files outside the list (such as `.meta`, `.svn-base`, `.png`, `.mp3`, `.dll`) are skipped completely.
- Dot-prefixed entries, version-control folders and Unity `Library` / `Temp` are never compared, even with `*`; `Library` / `Temp` are excluded only under a Unity project root. Comparing such a folder as the root still works normally.
- A folder whose files are all filtered out is not shown.
- With an existing result, clicking Save in the type editor re-runs the comparison with the new rules; F5 also re-runs it manually.

### Custom comparison types

Each custom group has its own name and suffix list, for example name `C#` with suffix `cs`.

- Choose + New type…, or select a built-in type and click Edit type…, to create a group from the current rules.
- With a custom group selected, Edit type… lets you rename it, add or remove suffixes, or delete the group.
- Names cannot duplicate built-in types or other groups.
- Input accepts `cs`, `.cs` and `*.cs`; separate multiple suffixes with spaces, commas or semicolons, then press Enter or click Add.
- Select one or more suffixes and click Remove selected, or press Delete.
- Checking Compare all files ignores the suffix list; adding a new suffix clears the checkbox automatically.
- Reset loads the built-in code/text suffixes; Clear empties the list.
- Save applies the group and current selection to `%APPDATA%\SideCompare\settings.json`, so they survive restarts.

## Keyboard shortcuts

Folder window:

| Shortcut | Action |
| --- | --- |
| `F5` | Compare |
| `Ctrl+1` | Choose the left folder |
| `Ctrl+2` | Choose the right folder |
| `Ctrl+Shift+S` | Swap sides |
| `Enter` | Open file / expand folder |
| `Space` | Expand or collapse folder |
| `→` | Expand folder |
| `←` | Collapse folder / go to parent |

File comparison window:

| Shortcut | Action |
| --- | --- |
| `F5` | Compare again (keeps unsaved edits; reloads from disk when clean) |
| `Ctrl+S` | Save the modified active side (or the other modified side when the active one is clean) |
| `Ctrl+F` | Open the search bar on the active side (`Enter` / `Shift+Enter` navigate matches) |
| `F3` / `Shift+F3` | Next / previous search match (wraps around) |
| `F7` | Next difference (wraps to the first at the end) |
| `Shift+F7` | Previous difference (wraps to the last at the start) |
| `Alt+↓` / `Alt+↑` | Next / previous difference (wraps around) |
| `Alt+←` / `Alt+→` | Copy the current difference block into the left / right editor |
| `Ctrl+A` | Select all text on the active side |
| `Ctrl+X` / `Ctrl+C` / `Ctrl+V` | Cut / copy / paste |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| Double-click / triple-click | Select the current word / current line |
| `Ctrl+1` / `Ctrl+2` | Choose the left / right file |
| `Ctrl+Shift+S` | Swap sides |
| `Esc` | Close an open search bar first; otherwise close the file comparison window |

## Running

Run the published build directly:

```powershell
.\publish\SideCompare.exe
```

Pick the left and right folders, then click Compare to start scanning. You can also pass two folders on the command line:

```powershell
.\publish\SideCompare.exe D:\path\left D:\path\right
```

Passing two files opens the file comparison window maximized:

```powershell
.\publish\SideCompare.exe .\samples\OrderService.left.cs .\samples\OrderService.right.cs
```

The repository includes `samples/demo-left` and `samples/demo-right`. With All files selected, the expected result is:

```text
left-only 2 · right-only 2 · different 2 · same 4
```

With the default Code & text type, `assets/logo.png` is skipped because its suffix does not match, so the result is same 3 with 1 file type unmatched.

## Build and test

Requirements: Windows + .NET SDK 10.

```powershell
dotnet build .\SideCompare.slnx -c Release
dotnet run --project .\tests\DiffTests\DiffTests.csproj -c Release
```

Tests cover additions, deletions and modifications, empty files, missing trailing newlines, ignoring whitespace/case, word-level and CJK diffs, randomized files, duplicate lines, 40k-line performance, GBK encoding detection, text search, selection and multi-line copy, layered line highlights, hex display text, folder states, content decision rules, type mismatches, case-insensitive pairing and more.

Publish a single-file build:

```powershell
dotnet publish .\src\SideCompare\SideCompare.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o .\publish
```

## Project layout

```text
side-compare/
├─ src/SideCompare/
│  ├─ Diff/                 Line/word diff and encoding detection
│  ├─ Directories/          Folder scanning, pairing and byte comparison
│  ├─ ViewModels/           Folder and file comparison view models
│  ├─ MainWindow.xaml       Main two-pane folder window
│  ├─ CompareTypeEditorWindow.xaml  Custom comparison type window
│  ├─ ColorSettingsWindow.xaml  Color customization window
│  └─ FileCompareWindow.xaml  File comparison window
├─ tests/DiffTests/         Diff and folder comparison regression tests
├─ samples/                 Demo files and demo folder trees
├─ docs/images/             README screenshots (all based on demo data)
├─ README.md                Simplified Chinese README
├─ README.en.md             English README
├─ publish/                 Published output
└─ SideCompare.slnx
```

## Privacy

- Folder scanning and comparison run locally, with no account, telemetry or upload logic. The app contacts the GitHub API only when you explicitly choose Help → Check for updates.
- Settings, recent folder history and custom rules are stored locally in `%APPDATA%\SideCompare\settings.json` and are never uploaded.
- Folder scanning and comparison are read-only by default. Edits in the file comparison window are written to disk only when you click Save or press `Ctrl+S`; copying a difference block only changes the editor text.
- Every screenshot in this repository uses the demo data under `samples/` or synthetic demo data, with the synthetic path `D:\SideCompareDemo`. They contain no real project names, user names or other personal information.
- Before sharing screenshots, check the path boxes, the recent-folder dropdowns and the filtered-items window, since those locations can reveal local paths.

## Known limitations

- The binary hex view is read-only; editing or copying raw bytes is not supported yet (the displayed hex / ASCII text can be selected and copied). Files larger than 4 MB only preview the area around the first difference.
- Binary detection uses NUL bytes and the ratio of control characters in the first 8 KB, so BOM-less UTF-16 or text with many control characters can be misclassified.
- The file comparison window loads at most 256 MB per file and shows a message above that limit.
- Symbolic links, directory junctions and other reparse points are not followed, avoiding cycles.
- For accuracy, every equal-size file is read in full; the first comparison of a large folder can take a while.
- Folder synchronization, three-way comparison and custom content filters are not implemented yet.

## Check for updates

Choose **Help → Check for updates** (帮助 → 检测更新) in the window. The app compares its version with the latest stable GitHub release and offers to open the release page when an update is available. It also reports missing releases and connection errors.
