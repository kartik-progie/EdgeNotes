#if DEBUG
using System.IO;
using System.Text;
using System.Windows.Documents;
using EdgeNotes.Editor;

namespace EdgeNotes.Diagnostics;

/// <summary>
/// Debug-only check that the editor converter doesn't lose or change anything:
/// note text -> editor document -> note text must come back identical.
/// Run with:  EdgeNotes.exe --selftest &lt;result-file&gt;
/// (Not included in Release builds.)
/// </summary>
internal static class SelfTest
{
    private static readonly (string Name, string Input, string Expected)[] Cases =
    [
        ("plain", "Just a line", "Just a line"),
        ("empty", "", ""),
        ("checklist", "- [ ] todo\n- [x] done", "- [ ] todo\n- [x] done"),
        ("bullets nested", "- one\n  - nested\n- two", "- one\n  - nested\n- two"),
        ("numbered", "1. first\n2. second\n3. third", "1. first\n2. second\n3. third"),
        ("renumbered", "3. a\n7. b", "1. a\n2. b"),
        ("formatting", "**bold** and *italic* and <u>under</u> and ~~strike~~",
                       "**bold** and *italic* and <u>under</u> and ~~strike~~"),
        ("bold+italic", "***both*** then *just italic*", "***both*** then *just italic*"),
        ("link", "see [docs](https://example.com/a) now", "see [docs](https://example.com/a) now"),
        ("escaped dash", "\\- not a list", "\\- not a list"),
        ("escaped number", "1\\. not numbered", "1\\. not numbered"),
        ("literal symbols", "a \\* star and \\[x\\] and C\\<3", "a \\* star and \\[x\\] and C\\<3"),
        ("blank line kept", "line one\n\nline three", "line one\n\nline three"),
        ("trailing blank dropped", "text\n\n", "text"),
        ("done + bold", "- [x] **bold done** rest", "- [x] **bold done** rest"),
        ("mixed", "Shopping\n- [ ] milk\n- [x] eggs\n\nIdeas\n1. *one*\n2. two",
                  "Shopping\n- [ ] milk\n- [x] eggs\n\nIdeas\n1. *one*\n2. two"),
    ];

    public static int Run(string resultFile)
    {
        var report = new StringBuilder();
        int failures = 0;

        foreach (var (name, input, expected) in Cases)
        {
            var doc = new FlowDocument();
            NoteDocument.Setup(doc, 18);
            NoteDocument.Load(doc, input);
            string output = NoteDocument.Save(doc);

            // Saving twice must be stable too.
            var doc2 = new FlowDocument();
            NoteDocument.Load(doc2, output);
            string output2 = NoteDocument.Save(doc2);

            bool ok = output == expected && output2 == expected;
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  {name}");
            if (!ok)
            {
                report.AppendLine($"      expected: {Show(expected)}");
                report.AppendLine($"      got:      {Show(output)}");
                report.AppendLine($"      2nd pass: {Show(output2)}");
            }
        }

        // ---- typing scenarios: same helpers the editor uses for SPACE and ENTER
        (string Name, string Keys, string Expected)[] typing =
        [
            ("auto checklist + exit list", "[ ] buy milk⏎call mom⏎⏎after", "- [ ] buy milk\n- [ ] call mom\nafter"),
            ("auto bullets then numbers", "- a⏎b⏎⏎1. x⏎y", "- a\n- b\n1. x\n2. y"),
            ("ticked auto checklist", "[x] done already", "- [x] done already"),
            ("dash inside text stays", "a - b", "a - b"),
            ("numbers mid-line stay", "call 1. now", "call 1. now"),
        ];
        foreach (var (name, keys, expected) in typing)
        {
            string output = Type(keys);
            bool ok = output == expected;
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  typing: {name}");
            if (!ok)
            {
                report.AppendLine($"      expected: {Show(expected)}");
                report.AppendLine($"      got:      {Show(output)}");
            }
        }

        // ---- note storage: reorder, delete + undo, move to top, save + reload
        foreach (var (name, ok, detail) in StoreChecks())
        {
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  store: {name}{(ok ? "" : "  -> " + detail)}");
        }

        // ---- Phase 5: shortcuts and settings.json
        foreach (var (name, ok, detail) in SettingsChecks())
        {
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  settings: {name}{(ok ? "" : "  -> " + detail)}");
        }

        // ---- Phase 6: backups, import/export
        foreach (var (name, ok, detail) in BackupAndExportChecks())
        {
            if (!ok) failures++;
            report.AppendLine($"{(ok ? "PASS" : "FAIL")}  backup/export: {name}{(ok ? "" : "  -> " + detail)}");
        }

        report.AppendLine(failures == 0 ? "ALL PASSED" : $"{failures} FAILED");
        File.WriteAllText(resultFile, report.ToString());
        return failures == 0 ? 0 : 1;
    }

    /// <summary>
    /// "Types" into an empty note, always at the end of the current line:
    /// '⏎' = Enter, ' ' goes through the auto-list check like a real space.
    /// </summary>
    private static string Type(string keys)
    {
        var doc = new FlowDocument();
        NoteDocument.Setup(doc, 18);
        NoteDocument.Load(doc, "");
        var line = (Paragraph)doc.Blocks.FirstBlock;

        foreach (char key in keys)
        {
            // Always type at the very end of the current line.
            TextPointer caret = line.ContentEnd.GetInsertionPosition(LogicalDirection.Backward);

            if (key == '⏎')
            {
                var next = NoteDocument.ListEnter(caret) ?? caret.InsertParagraphBreak();
                line = next.Paragraph ?? line;
            }
            else if (key == ' ' && NoteDocument.TryAutoList(caret) is { } moved)
            {
                line = moved.Paragraph ?? line;
            }
            else
            {
                new TextRange(caret, caret).Text = key.ToString();
            }
            NoteDocument.Normalize(doc);
        }
        return NoteDocument.Save(doc);
    }

    /// <summary>Runs NoteStore operations in a throwaway temp folder (never touches your real notes).</summary>
    private static List<(string Name, bool Ok, string Detail)> StoreChecks()
    {
        var results = new List<(string, bool, string)>();
        string folder = Path.Combine(Path.GetTempPath(), "EdgeNotes-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Services.NoteStore(folder);
            store.Load(); // creates the 3 welcome notes
            string Titles() => string.Join(",", store.ActiveNotes.Select(n => n.DisplayTitle));

            var ids = store.ActiveNotes.Select(n => n.Id).Reverse().ToList();
            store.SetOrder(ids);
            results.Add(("reorder", Titles() == "Ideas,Today,Welcome", Titles()));

            var today = store.ActiveNotes.First(n => n.Title == "Today");
            int index = store.Remove(today);
            bool removed = Titles() == "Ideas,Welcome";
            store.Insert(today, index);
            results.Add(("delete + undo", removed && Titles() == "Ideas,Today,Welcome", Titles()));

            store.MoveToTop(store.ActiveNotes.Last());
            results.Add(("move to top", Titles() == "Welcome,Ideas,Today", Titles()));

            var ideas = store.ActiveNotes.First(n => n.Title == "Ideas");
            ideas.IsArchived = true;
            ideas.CompletedUtc = DateTime.UtcNow;
            store.SaveNow();
            var reloaded = new Services.NoteStore(folder);
            reloaded.Load();
            bool ok = reloaded.ActiveNotes.Count() == 2 &&
                      reloaded.CompletedNotes.Single().Title == "Ideas" &&
                      reloaded.CompletedNotes.Single().CompletedUtc is not null &&
                      File.Exists(Path.Combine(folder, "notes.json.bak"));
            results.Add(("save + reload (completed kept, .bak made)", ok,
                         $"{reloaded.ActiveNotes.Count()} active, {reloaded.CompletedNotes.Count()} completed"));
        }
        catch (Exception ex)
        {
            results.Add(("store", false, ex.Message));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
        return results;
    }

    private static List<(string Name, bool Ok, string Detail)> SettingsChecks()
    {
        var results = new List<(string, bool, string)>();

        // Shortcut text parsing.
        (string Text, bool Valid)[] gestures =
        [
            ("Ctrl+Alt+N", true), ("ctrl + alt + a", true), ("Ctrl+Shift+F2", true), ("Win+Alt+5", true),
            ("Alt+.", true), ("N", false), ("Shift+N", false), ("Ctrl+Banana", false), ("", false), ("Ctrl+", false),
        ];
        foreach (var (text, valid) in gestures)
        {
            bool parsed = Services.HotkeyService.TryParse(text, out _, out _);
            results.Add(($"shortcut \"{text}\" valid={valid}", parsed == valid, $"parsed={parsed}"));
        }

        string folder = Path.Combine(Path.GetTempPath(), "EdgeNotes-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Services.SettingsStore(folder);

            // Missing file -> defaults, and the file is created.
            var first = store.Load(out _);
            results.Add(("missing file gives defaults", first is { Side: Models.DeckSide.Left, MaxVisibleTabs: 8 } &&
                         File.Exists(store.FilePath), "defaults not created"));

            // Save -> load round trip.
            var custom = new Models.AppSettings
            {
                Side = Models.DeckSide.Right, MaxVisibleTabs = 5, VerticalPosition = 0.3,
                Theme = Models.AppTheme.Dark, HideOverFullscreen = false, HotkeyNewNote = "Ctrl+Shift+N",
            };
            store.Save(custom);
            var back = store.Load(out _);
            bool same = back is not null && back.Side == custom.Side && back.MaxVisibleTabs == 5 &&
                        Math.Abs(back.VerticalPosition - 0.3) < 1e-9 && back.Theme == Models.AppTheme.Dark &&
                        !back.HideOverFullscreen && back.HotkeyNewNote == "Ctrl+Shift+N";
            results.Add(("save + reload", same, "values changed"));

            // A broken hand edit is reported and the file is left untouched.
            string broken = "{ \"side\": \"right\", oops }";
            File.WriteAllText(store.FilePath, broken);
            var bad = store.Load(out string? error);
            results.Add(("broken file reported, not overwritten",
                         bad is null && error is not null && File.ReadAllText(store.FilePath) == broken, error ?? "no error"));

            // Out-of-range values are fixed.
            File.WriteAllText(store.FilePath, "{ \"maxVisibleTabs\": 50, \"verticalPosition\": -3, \"monitor\": \"  \" }");
            var fixedUp = store.Load(out _);
            results.Add(("out-of-range values fixed",
                         fixedUp is { MaxVisibleTabs: 8, VerticalPosition: 0, Monitor: null }, "not normalized"));
            store.Dispose();
        }
        catch (Exception ex)
        {
            results.Add(("settings", false, ex.Message));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
        return results;
    }

    private static List<(string Name, bool Ok, string Detail)> BackupAndExportChecks()
    {
        var results = new List<(string, bool, string)>();
        string folder = Path.Combine(Path.GetTempPath(), "EdgeNotes-selftest-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Services.NoteStore(folder);
            store.Load();

            // Backups: never more than 5 kept.
            for (int i = 0; i < 8; i++)
            {
                store.BackupNow();
                System.Threading.Thread.Sleep(1100);   // backup names are per second
            }
            var backups = store.ListBackups();
            results.Add(("only the newest 5 backups kept", backups.Count == Services.NoteStore.BackupsToKeep &&
                         backups.All(b => b.NoteCount == 3), $"{backups.Count} backups"));

            // Tricky notes for export round trips.
            var notes = new List<Models.Note>
            {
                new() { Title = "Shopping", Color = Models.NoteColor.Green, Body = "- [ ] milk\n- [x] eggs" },
                new() { Title = "", Color = Models.NoteColor.Blue, Body = "untitled text\n# not a heading\n---\nafter rule" },
                new() { Title = "Done thing", Color = Models.NoteColor.Grey, Body = "**bold** end", IsArchived = true, CompletedUtc = DateTime.UtcNow },
            };

            // Markdown: export then import keeps titles, text, colors, completed.
            string md = Path.Combine(folder, "export.md");
            Services.ImportExport.ExportMarkdown(md, notes);
            var fromMd = Services.ImportExport.Import(md);
            static string Plain(string body) =>
                string.Join("\n", Text.NoteFormat.ParseLines(body).Select(l => l.Kind + ":" + Text.NoteFormat.PlainText(l.Text)));
            bool mdOk = fromMd.Count == 3 &&
                        fromMd.Zip(notes).All(p => p.First.Title == p.Second.Title &&
                                                   p.First.Color == p.Second.Color &&
                                                   p.First.IsArchived == p.Second.IsArchived &&
                                                   Plain(p.First.Body) == Plain(p.Second.Body));
            results.Add(("markdown export -> import", mdOk,
                         string.Join(" | ", fromMd.Select(n => $"{n.Title}/{n.Color}/{n.Body.Replace("\n", "\\n")}"))));

            // A plain .md file without our headings becomes notes too.
            var plain = Services.ImportExport.FromMarkdown("intro line\n\n# First\nhello\n## Second\n- a\n- b", "MyFile");
            results.Add(("plain markdown splits on headings",
                         plain.Count == 3 && plain[0].Title == "MyFile" && plain[1].Title == "First" && plain[2].Body == "- a\n- b",
                         string.Join(" | ", plain.Select(n => n.Title))));

            // JSON: identical round trip, and importing the same file twice adds nothing.
            string json = Path.Combine(folder, "export.json");
            Services.ImportExport.ExportJson(json, notes);
            var fromJson = Services.ImportExport.Import(json);
            bool jsonOk = fromJson.Count == 3 && fromJson.Zip(notes).All(p =>
                p.First.Id == p.Second.Id && p.First.Title == p.Second.Title && p.First.Body == p.Second.Body);
            results.Add(("json export -> import", jsonOk, $"{fromJson.Count} notes"));

            int before = store.Notes.Count;
            int firstAdd = store.AddImported(Services.ImportExport.Import(json)).Count;
            int secondAdd = store.AddImported(Services.ImportExport.Import(json)).Count;
            results.Add(("import twice adds once", firstAdd == 3 && secondAdd == 0 && store.Notes.Count == before + 3,
                         $"first {firstAdd}, second {secondAdd}"));

            // Restore swap and undo.
            var previous = store.ReplaceAll(fromMd);
            bool swapped = store.Notes.Count == 3;
            store.ReplaceAll(previous);
            results.Add(("restore + undo", swapped && store.Notes.Count == before + 3, $"{store.Notes.Count}"));
        }
        catch (Exception ex)
        {
            results.Add(("backup/export", false, ex.ToString()));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
        return results;
    }

    private static string Show(string s) => "\"" + s.Replace("\n", "\\n") + "\"";
}
#endif
