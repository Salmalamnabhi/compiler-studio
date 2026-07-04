using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;
using ICSharpCode.AvalonEdit.Rendering;
using System.Xml;

namespace CompilerStudio;

// ── WPF binding models ──────────────────────────────────────────────────────

public class TokenItem
{
    public string Cat { get; set; } = "";
    public string Val { get; set; } = "";
    public string Loc { get; set; } = "";
}

public class IdentifierEntry
{
    public string Name  { get; set; } = "";
    public string Type  { get; set; } = "";
    public string Value { get; set; } = "";
}

// ── Compiler support classes ────────────────────────────────────────────────

internal class CompToken
{
    public string Type  { get; }
    public string Value { get; }
    public CompToken(string t, string v) { Type = t; Value = v; }
}

internal class CompIdentifier
{
    public string Name  { get; }
    public string Type  { get; set; } = "";
    public string Value { get; set; } = "";
    public CompIdentifier(string name) { Name = name; }

    public int AsInt()
    {
        if (Value != "" && int.TryParse(Value, out int v)) return v;
        return -1;
    }
}

internal class CompIdTable
{
    private readonly List<CompIdentifier> _t = new();

    public bool Exists(string name) => _t.Any(i => i.Name == name);

    public bool Add(string name)
    {
        if (Exists(name)) return false;
        _t.Add(new CompIdentifier(name));
        return true;
    }

    public string GetValue(string name) => Get(name)?.Value ?? "name not exist";
    public int    GetValueAsInt(string name) => Get(name)?.AsInt() ?? -1;
    public string GetType(string name) => Get(name)?.Type ?? "name not exist";

    public bool SetValue(string name, string value)
    {
        var id = Get(name);
        if (id == null) return false;
        id.Value = value;
        return true;
    }

    public bool SetType(string name, string type)
    {
        var id = Get(name);
        if (id == null || id.Type != "") return false;
        id.Type = type;
        return true;
    }

    public void Clear() => _t.Clear();

    public string Dump() => string.Join(" ", _t.Select(i =>
        $"{i.Name}, {(i.Type == "" ? "{type}" : i.Type)}, {(i.Value == "" ? "{value}" : i.Value)};"));

    public IEnumerable<CompIdentifier> GetAll() => _t;

    private CompIdentifier? Get(string name) => _t.FirstOrDefault(i => i.Name == name);
}

internal class CompConsts
{
    private readonly List<string> _t = new();
    public void Add(string v) { if (!_t.Contains(v)) _t.Add(v); }
    public void Clear() => _t.Clear();
    public string Dump() => string.Join(", ", _t);
    public IEnumerable<string> GetAll() => _t;
}

internal class CompTemps
{
    private readonly List<string> _t = new();

    public CompIdentifier Create()
    {
        string name = "T" + (_t.Count + 1);
        _t.Add(name);
        return new CompIdentifier(name);
    }

    public void Clear() => _t.Clear();
    public string Dump() => string.Join(", ", _t);
    public IEnumerable<string> GetAll() => _t;
}

internal class QuadEntry
{
    public string Op { get; }
    public string A  { get; }
    public string B  { get; }
    public string R  { get; set; }
    public QuadEntry(string op, string a, string b, string r) { Op = op; A = a; B = b; R = r; }
    public override string ToString() => $"( {Op} , {A} , {B} , {R} )";
}

internal class QuadTable
{
    private readonly List<QuadEntry> _t = new();
    public int NXQ => _t.Count;

    public void Add(string op, string a, string b, string r) => _t.Add(new QuadEntry(op, a, b, r));

    public int LastIndex => _t.Count - 1;

    public bool UpdateResult(int index, string r)
    {
        if (index < 0 || index >= _t.Count) return false;
        _t[index].R = r;
        return true;
    }

    public IEnumerable<string> Dump() => _t.Select((e, i) => $"({i}) {e}");
    public void Clear() => _t.Clear();
}

// ── Main window ─────────────────────────────────────────────────────────────

public partial class MainWindow : Window
{
    // ── compiler state ──────────────────────────────────────────────────────
    private string       _ip   = "";
    private int          _ptr;
    private int          _line, _col;
    private CompIdTable  _idents = new();
    private CompConsts   _consts = new();
    private CompTemps    _temps  = new();
    private QuadTable    _qt     = new();
    private CompToken    _cur    = new("", "");

    // ── output buckets ──────────────────────────────────────────────────────
    private readonly List<string>    _log      = new();
    private readonly List<string>    _sem      = new();
    private readonly List<TokenItem> _tokItems = new();
    private int _errCount;

    // ── tab & panel buttons ─────────────────────────────────────────────────
    private List<Button> _tabs       = new();
    private List<Button> _panelTabs  = new();

    // ── session state ────────────────────────────────────────────────────────
    private string       _currentFile = "";
    private readonly List<string> _sessionLog     = new();
    private readonly List<string> _recentFiles    = new();
    private readonly List<string> _sessionHistory = new();

    // ── ctor ────────────────────────────────────────────────────────────────

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var asm = Assembly.GetExecutingAssembly();
        var res = asm.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("CustomLang.xshd"));
        if (res != null)
        {
            using var stream = asm.GetManifestResourceStream(res)!;
            using var xr = new XmlTextReader(stream);
            Editor.SyntaxHighlighting = HighlightingLoader.Load(xr, HighlightingManager.Instance);
        }

        Editor.TextArea.SelectionBrush = new SolidColorBrush(Color.FromArgb(70, 137, 180, 250));
        Editor.Text = "int $x$, $y$;\n$x$ = 10;\n$y$ = $x$ + 5;\n";

        _tabs = new List<Button>
        {
            Btn_ParseTree, Btn_Quads, Btn_Tokens, Btn_Symbols, Btn_Summary, Btn_Errors
        };

        _panelTabs = new List<Button>
        {
            BtnPanel_SessionLog, BtnPanel_RecentFiles, BtnPanel_SessionHistory
        };

        SelectTab("Errors");
        SelectPanelTab("SessionLog");
        LogSession("Session initialized.");
        LogSession("Open a source file, load the demo, or press Compile to begin.");
    }

    // ── tab management ──────────────────────────────────────────────────────

    private static readonly SolidColorBrush ActiveBg = new(Color.FromRgb(0x31, 0x32, 0x44));
    private static readonly SolidColorBrush IdleBg   = Brushes.Transparent;
    private static readonly SolidColorBrush ActiveFg = new(Color.FromRgb(0x89, 0xB4, 0xFA));
    private static readonly SolidColorBrush IdleFg   = new(Color.FromRgb(0x58, 0x5B, 0x70));

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SelectTab(tag);
    }

    private void SelectTab(string tag)
    {
        foreach (var btn in _tabs)
        {
            bool active = (string)btn.Tag == tag;
            btn.Background = active ? ActiveBg : IdleBg;
            btn.Foreground = active ? ActiveFg : IdleFg;
        }

        View_Errors.Visibility   = tag == "Errors"    ? Visibility.Visible : Visibility.Collapsed;
        View_Tokens.Visibility   = tag == "Tokens"    ? Visibility.Visible : Visibility.Collapsed;
        View_Quads.Visibility    = tag == "Quads"     ? Visibility.Visible : Visibility.Collapsed;
        View_Symbols.Visibility  = tag == "Symbols"   ? Visibility.Visible : Visibility.Collapsed;
        View_Summary.Visibility  = tag == "Summary"   ? Visibility.Visible : Visibility.Collapsed;
        View_ParseLog.Visibility = tag == "ParseTree" ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── panel tab management ────────────────────────────────────────────────

    private void PanelTab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string tag)
            SelectPanelTab(tag);
    }

    private void SelectPanelTab(string tag)
    {
        foreach (var btn in _panelTabs)
        {
            bool active = (string)btn.Tag == tag;
            btn.Background = active ? ActiveBg : IdleBg;
            btn.Foreground = active ? ActiveFg : IdleFg;
        }
        BottomView_Log.Visibility     = tag == "SessionLog"     ? Visibility.Visible : Visibility.Collapsed;
        BottomView_Files.Visibility   = tag == "RecentFiles"    ? Visibility.Visible : Visibility.Collapsed;
        BottomView_History.Visibility = tag == "SessionHistory" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LogSession(string msg)
    {
        _sessionLog.Insert(0, $"[{DateTime.Now:HH:mm:ss}]  {msg}");
        if (SessionLogList != null)
        {
            SessionLogList.ItemsSource = null;
            SessionLogList.ItemsSource = _sessionLog;
        }
    }

    private void AddSessionHistory(string entry)
    {
        _sessionHistory.Insert(0, $"[{DateTime.Now:HH:mm:ss}]  {entry}");
        if (SessionHistoryList != null)
        {
            SessionHistoryList.ItemsSource = null;
            SessionHistoryList.ItemsSource = _sessionHistory;
        }
    }

    private void AddToRecentFiles(string path)
    {
        _recentFiles.Remove(path);
        _recentFiles.Insert(0, path);
        if (_recentFiles.Count > 12) _recentFiles.RemoveAt(12);
        RecentFilesList.ItemsSource = null;
        RecentFilesList.ItemsSource = _recentFiles;
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        _sessionLog.Clear();
        SessionLogList.ItemsSource = null;
    }

    // ── sidebar handlers ────────────────────────────────────────────────────

    private void BtnCompile_Click(object sender, RoutedEventArgs e)
    {
        BtnTranslate_Click(sender, e);
        string status = _errCount == 0 ? "Success — 0 errors" : $"Failed — {_errCount} error(s)";
        LogSession($"Compile: {status}");
        AddSessionHistory($"Translate  |  {status}  |  {_qt.NXQ} quads");
    }

    private void BtnRunTests_Click(object sender, RoutedEventArgs e)
    {
        LogSession("Run Tests: no test suite configured.");
    }

    private void BtnExportReport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text Files (*.txt)|*.txt",
            FileName = "compiler_report",
            Title = "Export Report"
        };
        if (dlg.ShowDialog() != true) return;

        var sb = new System.Text.StringBuilder();
        sb.AppendLine("=== COMPILER REPORT ===");
        sb.AppendLine($"Errors: {_errCount}   Tokens: {_tokItems.Count}   Quads: {_qt.NXQ}");
        sb.AppendLine();
        sb.AppendLine("=== TOKENS ===");
        foreach (var t in _tokItems) sb.AppendLine($"{t.Cat,-28}{t.Val,-16}{t.Loc}");
        sb.AppendLine();
        sb.AppendLine("=== PARSE LOG ===");
        foreach (var l in _log) sb.AppendLine(l);
        sb.AppendLine();
        sb.AppendLine("=== QUADS ===");
        foreach (var q in _qt.Dump()) sb.AppendLine(q);
        sb.AppendLine();
        sb.AppendLine("=== SEMANTIC OUTPUT ===");
        foreach (var s in _sem) sb.AppendLine(s);

        System.IO.File.WriteAllText(dlg.FileName, sb.ToString());
        LastOutputText.Text = System.IO.Path.GetFileName(dlg.FileName);
        LogSession($"Report exported → {System.IO.Path.GetFileName(dlg.FileName)}");
        AddToRecentFiles(dlg.FileName);
    }

    private void BtnOpenOutput_Click(object sender, RoutedEventArgs e) => SelectTab("Quads");

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            Title = "Open Source File"
        };
        if (dlg.ShowDialog() != true) return;
        Editor.Text = System.IO.File.ReadAllText(dlg.FileName);
        _currentFile = dlg.FileName;
        CurrentFileText.Text = System.IO.Path.GetFileName(dlg.FileName);
        AddToRecentFiles(dlg.FileName);
        LogSession($"Opened: {System.IO.Path.GetFileName(dlg.FileName)}");
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        if (_currentFile != "")
        {
            System.IO.File.WriteAllText(_currentFile, Editor.Text);
            LogSession($"Saved: {System.IO.Path.GetFileName(_currentFile)}");
            return;
        }
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "Text Files (*.txt)|*.txt|All Files (*.*)|*.*",
            Title = "Save Source File"
        };
        if (dlg.ShowDialog() != true) return;
        System.IO.File.WriteAllText(dlg.FileName, Editor.Text);
        _currentFile = dlg.FileName;
        CurrentFileText.Text = System.IO.Path.GetFileName(dlg.FileName);
        AddToRecentFiles(dlg.FileName);
        LogSession($"Saved: {System.IO.Path.GetFileName(dlg.FileName)}");
    }

    private void BtnLoadDemo_Click(object sender, RoutedEventArgs e)
    {
        Editor.Text =
            "int $x$, $y$, $z$;\n" +
            "$x$ = 10;\n" +
            "$y$ = 5;\n" +
            "if ($x$ > $y$) then\n" +
            "  $z$ = $x$ + $y$;\n" +
            "else\n" +
            "  $z$ = $x$ * $y$;\n" +
            "$z$ = $z$ + 1;\n";
        _currentFile = "";
        CurrentFileText.Text = "Working from memory buffer";
        LogSession("Demo code loaded.");
    }

    private void BtnInspector_Click(object sender, RoutedEventArgs e) => SelectTab("Symbols");

    private void BtnLayoutEditor_Click(object sender, RoutedEventArgs e) => Editor.Focus();

    private void BtnLayoutLog_Click(object sender, RoutedEventArgs e) => SelectPanelTab("SessionLog");

    // ── editor run button handlers ──────────────────────────────────────────

    private void BtnLexical_Click(object sender, RoutedEventArgs e)
    {
        ResetAll(clearToks: true);
        RunLexer();
        RefreshUI();
        SelectTab("Tokens");
        LogSession($"Lex: {_tokItems.Count} tokens, {_errCount} error(s)");
        AddSessionHistory($"Lex  |  {_tokItems.Count} tokens  |  {_errCount} errors");
    }

    private void BtnSyntax_Click(object sender, RoutedEventArgs e)
    {
        ResetAll(clearToks: true);
        RunLexer();
        ResetParser();
        Print("[#](" + _cur.Type + ", " + _cur.Value + ")");
        ParseProgram();
        Print("");
        Print("Syntax analysis completed.");
        Print("identifier table: " + _idents.Dump());
        Print("const table: " + _consts.Dump());
        RefreshUI();
        SelectTab("ParseTree");
        LogSession($"Parse: {_errCount} error(s)");
        AddSessionHistory($"Parse  |  {_errCount} errors  |  {_tokItems.Count} tokens");
    }

    private void BtnTranslate_Click(object sender, RoutedEventArgs e)
    {
        ResetAll(clearToks: true);
        RunLexer();
        ResetParser();
        Print("[#](" + _cur.Type + ", " + _cur.Value + ")");
        if (TranslateProgram())
        {
            Print("Syntax analysis completed.");
            Sem("Target code:");
        }
        Print("identifier table: " + _idents.Dump());
        Print("const table: " + _consts.Dump());
        Print("temp var table: " + _temps.Dump());
        RefreshUI();
        SelectTab("Quads");
        // only log when called directly from the ▶ Translate button (not from BtnCompile)
    }

    // ── state management ────────────────────────────────────────────────────

    private void ResetAll(bool clearToks)
    {
        _idents.Clear(); _consts.Clear(); _temps.Clear(); _qt.Clear();
        _log.Clear(); _sem.Clear(); _errCount = 0;
        _ptr = 0; _line = 1; _col = 1;
        _cur = new("", "");
        if (clearToks) _tokItems.Clear();
    }

    private void ResetParser()
    {
        _idents.Clear(); _consts.Clear(); _temps.Clear(); _qt.Clear();
        _log.Clear(); _sem.Clear(); _errCount = 0;
        _ip  = Editor.Text + "#";
        _ptr = 0; _line = 1; _col = 1;
        _cur = NextInput();
    }

    // ── compiler output helpers ─────────────────────────────────────────────

    private void Print(string s)
    {
        _log.Add(s);
        if (s.StartsWith("Error:", StringComparison.OrdinalIgnoreCase))
            _errCount++;
    }

    private void Sem(string s)
    {
        _sem.Add(s);
        if (s.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
            _errCount++;
    }

    // ── lexer ────────────────────────────────────────────────────────────────
    // Used for the Tokens tab (RunLexer) and by the parser (NextInput).
    // Identifiers use the $name$ notation: $[a-z][a-z0-9]*$

    private CompToken NextInput()
    {
        string tok = "";
        int    state = 1;

        while (_ip[_ptr] != '#')
        {
            char c = _ip[_ptr];

            if (c == ' ' || c == '\t') { _ptr++; _col++; continue; }
            if (c == '\r')             { _ptr++; continue; }
            if (c == '\n')             { _ptr++; _line++; _col = 1; continue; }

            // ── identifier: $name$ ─────────────────────────────────────────
            if (state == 1 && c == '$')      { state = 2; tok += c; _ptr++; _col++; continue; }
            if (state == 2 && c >= 'a' && c <= 'z') { state = 3; tok += c; _ptr++; _col++; continue; }
            if (state == 3 && ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')))
                                             { tok += c; _ptr++; _col++; continue; }
            if (state == 3 && c == '$')      { tok += c; _ptr++; _col++; _idents.Add(tok); return new("identifier", tok); }
            if (state == 3)                  { _idents.Add(tok); return new("identifier", tok); }

            // ── constant (integer) ────────────────────────────────────────
            if (state == 1 && c >= '0' && c <= '9') { state = 4; tok += c; _ptr++; _col++; continue; }
            if (state == 4 && c >= '0' && c <= '9') { tok += c; _ptr++; _col++; continue; }
            if (state == 4)                          { _consts.Add(tok); return new("constant", tok); }

            // ── keywords ──────────────────────────────────────────────────
            if (state == 1 && c == 'i') { state = 6;  tok += c; _ptr++; _col++; continue; }
            if (state == 6 && c == 'f') { tok += c; _ptr++; _col++; return new("keyword if", tok); }
            if (state == 6 && c == 'n') { state = 8;  tok += c; _ptr++; _col++; continue; }
            if (state == 8 && c == 't') { tok += c; _ptr++; _col++; return new("variable description", tok); }
            if (state == 6 || state == 8) { _ptr++; return new("error", tok); }

            if (state == 1 && c == 't') { state = 10; tok += c; _ptr++; _col++; continue; }
            if (state == 10 && c == 'h') { state = 11; tok += c; _ptr++; _col++; continue; }
            if (state == 11 && c == 'e') { state = 12; tok += c; _ptr++; _col++; continue; }
            if (state == 12 && c == 'n') { tok += c; _ptr++; _col++; return new("keyword then", tok); }
            if (state >= 10 && state <= 12) { _ptr++; return new("error", tok); }

            if (state == 1 && c == 'd') { state = 13; tok += c; _ptr++; _col++; continue; }
            if (state == 13 && c == 'o') { tok += c; _ptr++; _col++; return new("keyword do", tok); }
            if (state == 13) { _ptr++; return new("error", tok); }

            if (state == 1 && c == 'w') { state = 15; tok += c; _ptr++; _col++; continue; }
            if (state == 15 && c == 'h') { state = 16; tok += c; _ptr++; _col++; continue; }
            if (state == 16 && c == 'i') { state = 17; tok += c; _ptr++; _col++; continue; }
            if (state == 17 && c == 'l') { state = 18; tok += c; _ptr++; _col++; continue; }
            if (state == 18 && c == 'e') { tok += c; _ptr++; _col++; return new("keyword while", tok); }
            if (state >= 15 && state <= 18) { _ptr++; return new("error", tok); }

            if (state == 1 && c == 'b') { state = 20; tok += c; _ptr++; _col++; continue; }
            if (state == 20 && c == 'e') { state = 21; tok += c; _ptr++; _col++; continue; }
            if (state == 21 && c == 'g') { state = 22; tok += c; _ptr++; _col++; continue; }
            if (state == 22 && c == 'i') { state = 23; tok += c; _ptr++; _col++; continue; }
            if (state == 23 && c == 'n') { tok += c; _ptr++; _col++; return new("keyword begin", tok); }
            if (state >= 20 && state <= 23) { _ptr++; return new("error", tok); }

            if (state == 1 && c == 'e') { state = 25; tok += c; _ptr++; _col++; continue; }
            if (state == 25 && c == 'n') { state = 26; tok += c; _ptr++; _col++; continue; }
            if (state == 26 && c == 'd') { tok += c; _ptr++; _col++; return new("keyword end", tok); }
            if (state == 25 && c == 'l') { state = 28; tok += c; _ptr++; _col++; continue; }
            if (state == 28 && c == 's') { state = 29; tok += c; _ptr++; _col++; continue; }
            if (state == 29 && c == 'e') { tok += c; _ptr++; _col++; return new("keyword else", tok); }
            if (state == 25 || state == 26 || state == 28 || state == 29) { _ptr++; return new("error", tok); }

            // ── single-char tokens ─────────────────────────────────────────
            if (state == 1 && c == ';') { _ptr++; _col++; return new("separator semicolon", ";"); }
            if (state == 1 && c == ',') { _ptr++; _col++; return new("separator comma",     ","); }
            if (state == 1 && c == '(') { _ptr++; _col++; return new("left bracket",        "("); }
            if (state == 1 && c == ')') { _ptr++; _col++; return new("right bracket",       ")"); }
            if (state == 1 && c == '+') { _ptr++; _col++; return new("add operator",        "+"); }
            if (state == 1 && c == '-') { _ptr++; _col++; return new("sub operator",        "-"); }
            if (state == 1 && c == '*') { _ptr++; _col++; return new("mul operator",        "*"); }

            // ── two-char operators ─────────────────────────────────────────
            if (state == 1  && c == '<') { state = 31; tok += c; _ptr++; _col++; continue; }
            if (state == 31 && c == '=') { tok += c; _ptr++; _col++; return new("logical operator", tok); }
            if (state == 31)             { return new("logical operator", tok); }

            if (state == 1  && c == '>') { state = 33; tok += c; _ptr++; _col++; continue; }
            if (state == 33 && c == '=') { tok += c; _ptr++; _col++; return new("logical operator", tok); }
            if (state == 33)             { return new("logical operator", tok); }

            if (state == 1  && c == '!') { state = 35; tok += c; _ptr++; _col++; continue; }
            if (state == 35 && c == '=') { tok += c; _ptr++; _col++; return new("logical operator", tok); }
            if (state == 35)             { _ptr++; return new("error", tok); }

            if (state == 1  && c == '=') { state = 37; tok += c; _ptr++; _col++; continue; }
            if (state == 37 && c == '=') { tok += c; _ptr++; _col++; return new("logical operator",    tok); }
            if (state == 37)             { return new("assignment operator", tok); }

            _ptr++;
            return new("error", c.ToString());
        }
        return new("#", "#");
    }

    // RunLexer: inline loop that populates _tokItems (mirrors button1_Click)
    private void RunLexer()
    {
        string src = Editor.Text + "#";
        int    ptr = 0, line = 1, col = 1, state = 1;
        string tok = "";
        var localId = new CompIdTable();
        var localC  = new CompConsts();

        void Emit(string type, string val, int l, int c)
            => _tokItems.Add(new TokenItem { Cat = type, Val = val, Loc = $"L{l}:{c}" });

        while (src[ptr] != '#')
        {
            char c = src[ptr];
            if (c == ' ' || c == '\t') { ptr++; col++; continue; }
            if (c == '\r')             { ptr++; continue; }
            if (c == '\n')             { ptr++; line++; col = 1; continue; }

            int tl = line, tc = col;

            if (state == 1 && c == '$')      { state = 2; tok += c; ptr++; col++; continue; }
            if (state == 2 && c >= 'a' && c <= 'z') { state = 3; tok += c; ptr++; col++; continue; }
            if (state == 3 && ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9')))
                                             { tok += c; ptr++; col++; continue; }
            if (state == 3 && c == '$')      { tok += c; ptr++; col++; localId.Add(tok); Emit("identifier", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 3)                  { localId.Add(tok); Emit("identifier", tok, tl, tc); tok = ""; state = 1; continue; }

            if (state == 1 && c >= '0' && c <= '9') { state = 4; tok += c; ptr++; col++; continue; }
            if (state == 4 && c >= '0' && c <= '9') { tok += c; ptr++; col++; continue; }
            if (state == 4)                          { localC.Add(tok); Emit("constant", tok, tl, tc); tok = ""; state = 1; continue; }

            if (state == 1 && c == 'i') { state = 6;  tok += c; ptr++; col++; continue; }
            if (state == 6 && c == 'f') { tok += c; ptr++; col++; Emit("keyword if", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 6 && c == 'n') { state = 8;  tok += c; ptr++; col++; continue; }
            if (state == 8 && c == 't') { tok += c; ptr++; col++; Emit("variable description", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 6 || state == 8) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == 't') { state = 10; tok += c; ptr++; col++; continue; }
            if (state == 10 && c == 'h') { state = 11; tok += c; ptr++; col++; continue; }
            if (state == 11 && c == 'e') { state = 12; tok += c; ptr++; col++; continue; }
            if (state == 12 && c == 'n') { tok += c; ptr++; col++; Emit("keyword then", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state >= 10 && state <= 12) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == 'd') { state = 13; tok += c; ptr++; col++; continue; }
            if (state == 13 && c == 'o') { tok += c; ptr++; col++; Emit("keyword do", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 13) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == 'w') { state = 15; tok += c; ptr++; col++; continue; }
            if (state == 15 && c == 'h') { state = 16; tok += c; ptr++; col++; continue; }
            if (state == 16 && c == 'i') { state = 17; tok += c; ptr++; col++; continue; }
            if (state == 17 && c == 'l') { state = 18; tok += c; ptr++; col++; continue; }
            if (state == 18 && c == 'e') { tok += c; ptr++; col++; Emit("keyword while", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state >= 15 && state <= 18) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == 'b') { state = 20; tok += c; ptr++; col++; continue; }
            if (state == 20 && c == 'e') { state = 21; tok += c; ptr++; col++; continue; }
            if (state == 21 && c == 'g') { state = 22; tok += c; ptr++; col++; continue; }
            if (state == 22 && c == 'i') { state = 23; tok += c; ptr++; col++; continue; }
            if (state == 23 && c == 'n') { tok += c; ptr++; col++; Emit("keyword begin", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state >= 20 && state <= 23) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == 'e') { state = 25; tok += c; ptr++; col++; continue; }
            if (state == 25 && c == 'n') { state = 26; tok += c; ptr++; col++; continue; }
            if (state == 26 && c == 'd') { tok += c; ptr++; col++; Emit("keyword end", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 25 && c == 'l') { state = 28; tok += c; ptr++; col++; continue; }
            if (state == 28 && c == 's') { state = 29; tok += c; ptr++; col++; continue; }
            if (state == 29 && c == 'e') { tok += c; ptr++; col++; Emit("keyword else", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 25 || state == 26 || state == 28 || state == 29) { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1 && c == ';') { ptr++; col++; Emit("separator semicolon", ";", tl, tc); continue; }
            if (state == 1 && c == ',') { ptr++; col++; Emit("separator comma",     ",", tl, tc); continue; }
            if (state == 1 && c == '(') { ptr++; col++; Emit("left bracket",        "(", tl, tc); continue; }
            if (state == 1 && c == ')') { ptr++; col++; Emit("right bracket",       ")", tl, tc); continue; }
            if (state == 1 && c == '+') { ptr++; col++; Emit("add operator",        "+", tl, tc); continue; }
            if (state == 1 && c == '-') { ptr++; col++; Emit("sub operator",        "-", tl, tc); continue; }
            if (state == 1 && c == '*') { ptr++; col++; Emit("mul operator",        "*", tl, tc); continue; }

            if (state == 1  && c == '<') { state = 31; tok += c; ptr++; col++; continue; }
            if (state == 31 && c == '=') { tok += c; ptr++; col++; Emit("logical operator", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 31)             { Emit("logical operator", tok, tl, tc); tok = ""; state = 1; continue; }

            if (state == 1  && c == '>') { state = 33; tok += c; ptr++; col++; continue; }
            if (state == 33 && c == '=') { tok += c; ptr++; col++; Emit("logical operator", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 33)             { Emit("logical operator", tok, tl, tc); tok = ""; state = 1; continue; }

            if (state == 1  && c == '!') { state = 35; tok += c; ptr++; col++; continue; }
            if (state == 35 && c == '=') { tok += c; ptr++; col++; Emit("logical operator", tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 35)             { Emit("error", tok, tl, tc); tok = ""; state = 1; ptr++; col++; continue; }

            if (state == 1  && c == '=') { state = 37; tok += c; ptr++; col++; continue; }
            if (state == 37 && c == '=') { tok += c; ptr++; col++; Emit("logical operator",    tok, tl, tc); tok = ""; state = 1; continue; }
            if (state == 37)             { Emit("assignment operator", tok, tl, tc); tok = ""; state = 1; continue; }

            Emit($"error", c.ToString(), tl, tc);
            ptr++; col++;
        }

        _errCount += _tokItems.Count(t => t.Cat.StartsWith("error"));
    }

    // ── parser helpers ───────────────────────────────────────────────────────

    private bool Match(string type)
    {
        if (_cur.Type == type)
        {
            Print("[Syntax]matching " + type + ", read head: " + _cur.Type + ", match successful");
            _cur = NextInput();
            Print("[Syntax](" + _cur.Type + ", " + _cur.Value + ")");
            if (_cur.Type == "#") Print("Lexical Analysis Complete with syntax Analysis");
            return true;
        }
        Print("[Syntax]matching " + type + ", read head: " + _cur.Type + ", match failed");
        _errCount++;
        return false;
    }

    // ── parser (ported from Form1.cs ParseXxx methods) ──────────────────────

    private bool ParseProgram()
    {
        Print("[Syntax] Derivation: <Program> → <Variable Declaration Part>;<Statement Part>");
        if (!ParseVarExplainSection()) { Print("Error: Failed to parse variable declaration part."); return false; }
        if (!Match("separator semicolon")) { Print("Error: Missing semicolon after variable declaration part."); return false; }
        if (!ParseStatementSection()) { Print("Error: Failed to parse statement section."); return false; }
        return true;
    }

    private bool ParseVarExplainSection()
    {
        Print("[Syntax] Derivation: <Variable Declaration Part> → <Variable Declaration> <Identifier List>");
        if (!Match("variable description")) { Print("Error: Failed to match variable description."); return false; }
        if (!ParseIdentifierList()) { Print("Error: Failed to parse identifier list."); return false; }
        return true;
    }

    private bool ParseIdentifierList()
    {
        Print("[Syntax] Derivation: <Identifier List> → <Identifier> <Identifier List Prime>");
        if (!Match("identifier")) { Print("Error: Failed to match identifier."); return false; }
        if (!ParseIdentifierListPrime()) { Print("Error: Failed to parse identifier list prime."); return false; }
        return true;
    }

    private bool ParseIdentifierListPrime()
    {
        if (_cur.Type == "separator comma")
        {
            Print("[Syntax] Derivation: <Identifier List Prime> → ,<Identifier> <Identifier List Prime>");
            Match("separator comma");
            Match("identifier");
            ParseIdentifierListPrime();
            return true;
        }
        Print("[Syntax] Derivation: <Identifier List Prime> → ε");
        return true;
    }

    private bool ParseStatementSection()
    {
        Print("[Syntax] Derivation: <Statement Section>  → <Statement> ; <Statement Section Prime>");
        if (!ParseStatement()) { Print("Error: Failed to parse statement."); return false; }
        if (!Match("separator semicolon")) { Print("Error: Missing semicolon after statement."); return false; }
        if (!ParseStatementSectionPrime()) { Print("Error: Failed to parse statement section prime."); return false; }
        return true;
    }

    private bool ParseStatementSectionPrime()
    {
        if (_cur.Type is "identifier" or "keyword if" or "keyword while")
        {
            Print("[Syntax] Derivation: <Statement Section Prime> → <Statement>;<Statement Section Prime>");
            ParseStatement();
            Match("separator semicolon");
            ParseStatementSectionPrime();
            return true;
        }
        Print("[Syntax] Derivation: <Statement Section Prime> → ε");
        return true;
    }

    private bool ParseStatement()
    {
        if (_cur.Type == "identifier")
        {
            Print("[Syntax] Derivation: <Statement> → <Assign Statement>");
            return ParseAssignStatement();
        }
        if (_cur.Type == "keyword if")
        {
            Print("[Syntax] Derivation: <Statement> → <If Statement>");
            return ParseIfStatement();
        }
        if (_cur.Type == "keyword while")
        {
            Print("[Syntax] Derivation: <Statement> → <While Statement>");
            return ParseWhileStatement();
        }
        return false;
    }

    private bool ParseAssignStatement()
    {
        Print("[Syntax] Derivation: <Assign Statement> → <Identifier> = <Expression>");
        if (!Match("identifier")) { Print("Error: Failed to match identifier."); return false; }
        if (!Match("assignment operator")) { Print("Error: Failed to match assignment operator."); return false; }
        if (!ParseExpression()) { Print("Error: Failed to parse expression."); return false; }
        return true;
    }

    private bool ParseExpression()
    {
        Print("[Syntax] Derivation: <Expression> → <Expression Item> <Expression Prime>");
        if (!ParseExpressionItem()) { Print("Error: Failed to parse expression item."); return false; }
        if (!ParseExpressionPrime()) { Print("Error: Failed to parse expression prime."); return false; }
        return true;
    }

    private bool ParseExpressionPrime()
    {
        if (_cur.Type == "add operator")
        {
            Print("[Syntax] Derivation: <Expression Prime> → + <Expression Item> <Expression Prime>");
            Match("add operator");
            ParseExpressionItem();
            ParseExpressionPrime();
            return true;
        }
        if (_cur.Type == "sub operator")
        {
            Print("[Syntax] Derivation: <Expression Prime> → - <Expression Item> <Expression Prime>");
            Match("sub operator");
            ParseExpressionItem();
            ParseExpressionPrime();
            return true;
        }
        Print("[Syntax] Derivation: <Expression Prime> → ε");
        return true;
    }

    private bool ParseExpressionItem()
    {
        Print("[Syntax] Derivation: <Expression Item> → <Expression Factor> <Expression Item Prime>");
        if (!ParseExpressionFactor()) { Print("Error: Failed to parse expression factor."); return false; }
        if (!ParseExpressionItemPrime()) { Print("Error: Failed to parse expression item prime."); return false; }
        return true;
    }

    private bool ParseExpressionItemPrime()
    {
        if (_cur.Type == "mul operator")
        {
            Print("[Syntax] Derivation: <Expression Item Prime> → <Multiplication Operator> <Expression Factor> <Expression Item Prime>");
            Match("mul operator");
            ParseExpressionFactor();
            ParseExpressionItemPrime();
            return true;
        }
        Print("[Syntax] Derivation: <Expression Item Prime> → ε");
        return true;
    }

    private bool ParseExpressionFactor()
    {
        if (_cur.Type == "identifier") { Print("[Syntax]Derivation: <Factor> → <Identifier>"); Match("identifier"); return true; }
        if (_cur.Type == "constant")   { Print("[Syntax]Derivation: <Factor> → <Constant>");   Match("constant");   return true; }
        if (_cur.Type == "left bracket")
        {
            Print("[Syntax]Derivation: <Factor> → (<Expression>)");
            Match("left bracket"); ParseExpression(); Match("right bracket");
            return true;
        }
        return false;
    }

    private bool ParseIfStatement()
    {
        Print("[Syntax]Derivation: <Conditional Statement> → if (<Condition>) then <Nested Statement>; else <Nested Statement>");
        if (!Match("keyword if"))       { Print("Error: Failed to match keyword if.");        return false; }
        if (!Match("left bracket"))     { Print("Error: Failed to match left bracket.");      return false; }
        if (!ParseLogicExpression())    { Print("Error: Failed to parse logic expression.");  return false; }
        if (!Match("right bracket"))    { Print("Error: Failed to match right bracket.");     return false; }
        if (!Match("keyword then"))     { Print("Error: Failed to match keyword then.");      return false; }
        if (!ParseNestedStatement())    { Print("Error: Failed to parse nested statement after then."); return false; }
        if (!Match("separator semicolon")) { Print("Error: Missing semicolon after nested statement."); return false; }
        if (!Match("keyword else"))     { Print("Error: Failed to match keyword else.");      return false; }
        if (!ParseNestedStatement())    { Print("Error: Failed to parse nested statement after else."); return false; }
        return true;
    }

    private bool ParseLogicExpression()
    {
        Print("[Syntax]Derivation: <Condition> → <Expression><Relational Operator><Expression>");
        if (!ParseExpression()) { Print("Error: Failed to parse first expression."); return false; }
        if (!Match("logical operator")) { Print("Error: Failed to match logical operator."); return false; }
        if (!ParseExpression()) { Print("Error: Failed to parse second expression."); return false; }
        return true;
    }

    private bool ParseNestedStatement()
    {
        if (_cur.Type is "identifier" or "keyword if" or "keyword while")
        {
            Print("[Syntax]Derivation: <Nested Statement> → <Statement>");
            return ParseStatement();
        }
        if (_cur.Type == "keyword begin")
        {
            Print("[Syntax]Derivation: <Nested Statement> → <Compound Statement>");
            return ParseCompoundStatement();
        }
        return false;
    }

    private bool ParseCompoundStatement()
    {
        Print("[Syntax]Derivation: <Compound Statement> → begin <Statement Part> end");
        if (!Match("keyword begin"))    { Print("Error: Failed to match keyword begin."); return false; }
        if (!ParseStatementSection())   { Print("Error: Failed to parse statement section."); return false; }
        if (!Match("keyword end"))      { Print("Error: Failed to match keyword end."); return false; }
        return true;
    }

    private bool ParseWhileStatement()
    {
        Print("[Syntax]Derivation: <Loop Statement> → while (<Condition>) do <Nested Statement>");
        if (!Match("keyword while"))  { Print("Error: Failed to match keyword while.");  return false; }
        if (!Match("left bracket"))   { Print("Error: Failed to match left bracket.");   return false; }
        if (!ParseLogicExpression())  { Print("Error: Failed to parse logic expression."); return false; }
        if (!Match("right bracket"))  { Print("Error: Failed to match right bracket.");  return false; }
        if (!Match("keyword do"))     { Print("Error: Failed to match keyword do.");     return false; }
        if (!ParseNestedStatement())  { Print("Error: Failed to parse nested statement."); return false; }
        return true;
    }

    // ── translator (ported from Form1.cs translateXxx methods) ──────────────

    private bool TranslateProgram()
    {
        Print("[Syntax]Derivation: <Program> → <Variable Explanation Section>;<Statement Section>#");
        if (!TranslateVarExplainSection()) { Sem("Semantic Error: Failed to translate <Variable Explanation Section>"); return false; }
        if (!Match("separator semicolon")) { Sem("Syntax Error: Missing separator"); return false; }
        if (!TranslateStatementSection())  { Sem("Semantic Error: Failed to translate <Statement Section>"); return false; }
        return true;
    }

    private bool TranslateVarExplainSection()
    {
        Print("[Syntax]Derivation: <Variable Declaration> → int <Identifier List>");
        if (!Match("variable description")) { Sem("Syntax Error: Missing Variable Declaration"); return false; }
        if (!TranslateIdentifierList("int")) { Sem("Semantic Error: Failed to translate Identifier List"); return false; }
        return true;
    }

    private bool TranslateIdentifierList(string type)
    {
        Print("[Syntax]Derivation: <Identifier List> → <Identifier> <Identifier List Prime>");
        if (_cur.Type != "identifier") { Sem("Syntax error: Missing identifier"); return false; }

        string idType = _idents.GetType(_cur.Value);
        if (idType != "" && idType != type) { Sem("Semantic error: Type conflict for identifier " + _cur.Value); return false; }
        if (idType == "")
        {
            if (!_idents.SetType(_cur.Value, type)) { Sem("Program error: Failed to update type of identifier " + _cur.Value); return false; }
            Print("[Translation]Assign type '" + type + "' to identifier " + _cur.Value + ";");
            Match("identifier");
        }
        if (!TranslateIdentifierListPrime(type)) { Sem("Semantic error: Failed to translate <Identifier List Prime>"); return false; }
        return true;
    }

    private bool TranslateIdentifierListPrime(string type)
    {
        if (_cur.Type == "separator comma")
        {
            Print("[Syntax]Derivation: <Identifier List Prime> → , <Identifier> <Identifier List Prime>");
            Match("separator comma");
            if (_cur.Type != "identifier") { Sem("Syntax error: Missing identifier"); return false; }

            string idType = _idents.GetType(_cur.Value);
            if (idType != "" && idType != type) { Sem("Semantic error: Identifier " + _cur.Value + " has a type conflict"); return false; }
            if (idType == "")
            {
                if (!_idents.SetType(_cur.Value, type)) { Sem("Program error: Failed to update the type of identifier " + _cur.Value); return false; }
                Print("[Translation]Fill the type of identifier " + _cur.Value + " with " + type + ";");
                Match("identifier");
            }
            if (!TranslateIdentifierListPrime(type)) { Sem("Semantic error: Failed to translate <Identifier List Prime>"); return false; }
            return true;
        }
        Print("[Syntax]Derivation: <Identifier List Prime> → ε");
        return true;
    }

    private bool TranslateStatementSection()
    {
        Print("[Syntax]Derivation: <StatementSection> → <Statement>;<StatementSectionPrime>");
        if (!TranslateStatement()) { Sem("Semantic error: Failed to translate <Statement>"); return false; }
        if (!Match("separator semicolon")) { Sem("Syntax error: Missing Delimiter Semicolon"); return false; }
        if (!TranslateStatementSectionPrime()) { Sem("Semantic error: Failed to translate <StatementSectionPrime>"); return false; }
        return true;
    }

    private bool TranslateStatementSectionPrime()
    {
        if (_cur.Type is "identifier" or "keyword if" or "keyword while")
        {
            Print("[Syntax]Derivation: <statement section prime> -> <statement>; <statement section prime>");
            if (!TranslateStatement()) { Sem("Semantic error: failed to translate <statement>"); return false; }
            if (!Match("separator semicolon")) { Sem("Syntax error: missing separator semicolon"); return false; }
            if (!TranslateStatementSectionPrime()) { Sem("Semantic error: failed to translate <statement section prime>"); return false; }
            return true;
        }
        Print("[Syntax]Derivation: <statement section prime> -> ε");
        return true;
    }

    private bool TranslateStatement()
    {
        if (_cur.Type == "identifier")
        {
            Print("[Syntax]Derivation: <statement> -> <assignment statement>");
            if (!TranslateAssignStatement()) { Sem("Semantic error: failed to translate <assignment statement>"); return false; }
        }
        else if (_cur.Type == "keyword if")
        {
            Print("[Syntax]Derivation: <statement> -> <conditional statement>");
            if (!TranslateIfStatement()) { Sem("Semantic error: failed to translate <conditional statement>"); return false; }
        }
        else if (_cur.Type == "keyword while")
        {
            Print("[Syntax]Derivation: <statement> -> <loop statement>");
            if (!TranslateWhileStatement()) { Sem("Semantic error: failed to translate <loop statement>"); return false; }
        }
        else
        {
            Print("Syntax error: unrecognized statement");
            return false;
        }
        return true;
    }

    private bool TranslateAssignStatement()
    {
        Print("[Syntax]Derivation: <assignment statement> -> <identifier> = <expression>");
        if (_cur.Type != "identifier") { Print("Syntax error: missing identifier"); return false; }
        if (!_idents.Exists(_cur.Value)) { Sem("Semantic error: identifier " + _cur.Value + " is undefined"); return false; }

        var lhs = new CompIdentifier(_cur.Value) { Type = _cur.Type };
        Match("identifier");
        Print("Translation: Obtaining the identifier for assignment statement: " + lhs.Name);
        if (!Match("assignment operator")) { Print("Syntax error: missing assignment operator"); return false; }

        var rhs = TranslateExpression();
        if (rhs.Name == "error") return false;
        if (rhs.AsInt() == -1)   { Sem("Semantic error: error occurred during expression evaluation"); return false; }

        _qt.Add("=", rhs.Name, "null", lhs.Name);
        _idents.SetValue(lhs.Name, rhs.Value);
        Print("Translation: Outputting quadruple of assignment statement");
        Print("Translation: Updating value of identifier " + lhs.Name + " to " + rhs.Value);
        return true;
    }

    private CompIdentifier TranslateExpression()
    {
        Print("[Syntax]Derivation: <expression> → <term><expressionPrime>");
        var item = TranslateExpressionItem();
        if (item.Name == "error") { Sem("Semantic error: failed to evaluate <term>"); return item; }
        var prime = TranslateExpressionPrime(item);
        if (prime.Name == "error") { Sem("Semantic error: failed to evaluate <expressionPrime>"); return prime; }
        return prime;
    }

    private CompIdentifier TranslateExpressionPrime(CompIdentifier op1)
    {
        if (_cur.Type == "add operator")
        {
            Print("[Syntax]Derivation: <expression prime> → <addition operator> <term> <expression prime>");
            Match("add operator");
            var op2 = TranslateExpressionItem();
            if (op2.Name == "error") { Sem("Semantic error: <term> calculation error"); return op2; }
            var tmp = _temps.Create();
            Print("[Translation]: Create temporary variable for addition operation");
            _qt.Add("+", op1.Name, op2.Name, tmp.Name);
            Print("[Translation]: Generate quadruple for addition operation");
            tmp.Type  = "int";
            tmp.Value = (op1.AsInt() + op2.AsInt()).ToString();
            return TranslateExpressionPrime(tmp);
        }
        if (_cur.Type == "sub operator")
        {
            Print("[Syntax]Derivation: <expression prime> → <subtraction operator> <term> <expression prime>");
            Match("sub operator");
            var op2 = TranslateExpressionItem();
            if (op2.Name == "error") { Sem("Semantic error: <term> calculation error"); return op2; }
            var tmp = _temps.Create();
            Print("[Translation]: Create temporary variable for subtraction operation");
            _qt.Add("-", op1.Name, op2.Name, tmp.Name);
            Print("[Translation]: Generate quadruple for subtraction operation");
            tmp.Type  = "int";
            tmp.Value = (op1.AsInt() - op2.AsInt()).ToString();
            return TranslateExpressionPrime(tmp);
        }
        Print("[Syntax]Derivation: <expression prime>  → ε");
        return op1;
    }

    private CompIdentifier TranslateExpressionItem()
    {
        Print("[Syntax]Derivation: <term> → <factor><termPrime>");
        var fac = TranslateExpressionFactor();
        if (fac.Name == "error") { Sem("Semantic error: Calculation error in <factor>"); return fac; }
        var prime = TranslateExpressionItemPrime(fac);
        if (prime.Name == "error") { Sem("Semantic error: Calculation error in <termPrime>"); return prime; }
        return prime;
    }

    private CompIdentifier TranslateExpressionItemPrime(CompIdentifier op1)
    {
        if (_cur.Type == "mul operator")
        {
            Print("[Syntax]Derivation: <termPrime> → <multiplication operator> <factor> <termPrime>");
            Match("mul operator");
            var op2 = TranslateExpressionFactor();
            if (op2.Name == "error") { Sem("Semantic error: Calculation error in <factor>"); return op2; }
            var tmp = _temps.Create();
            Print("[Translation]: Create temporary variable for multiplication operation");
            _qt.Add("*", op1.Name, op2.Name, tmp.Name);
            Print("[Translation]: Generate quadruple for multiplication operation");
            tmp.Type  = "int";
            tmp.Value = (op1.AsInt() * op2.AsInt()).ToString();
            return TranslateExpressionItemPrime(tmp);
        }
        Print("[Syntax]Derivation: <termPrime> → ε");
        return op1;
    }

    private CompIdentifier TranslateExpressionFactor()
    {
        if (_cur.Type == "identifier")
        {
            Print("[Syntax]Derivation: <Factor> → <Identifier>");
            string v = _cur.Value;
            if (!_idents.Exists(v))          { Sem("Semantic Error: Identifier " + v + " is undefined"); return Error(); }
            if (_idents.GetValue(v) == "")   { Sem("Semantic Error: Identifier " + v + " lacks an initial value"); return Error(); }
            var id = new CompIdentifier(v)   { Type = _idents.GetType(v), Value = _idents.GetValue(v) };
            Print("[Translation]Get the value of the identifier in the expression");
            Match("identifier");
            return id;
        }
        if (_cur.Type == "constant")
        {
            Print("[Syntax]Derivation: <Factor> → <Constant>");
            var id = new CompIdentifier(_cur.Value) { Type = "int", Value = _cur.Value };
            Match("constant");
            return id;
        }
        if (_cur.Type == "left bracket")
        {
            Print("[Syntax]Derivation: <Factor> → (<Expression>)");
            Match("left bracket");
            var id = TranslateExpression();
            if (id.Name == "error") { Sem("Semantic Error: Error calculating the expression"); return Error(); }
            Match("right bracket");
            return id;
        }
        return Error();
    }

    private bool TranslateIfStatement()
    {
        Print("[Syntax]Derivation: <Conditional statement> → if (<Condition>) then <Nested statement>; else <Nested statement>");
        Match("keyword if");
        Match("left bracket");
        var cond = TranslateLogicExpression();
        if (cond.Name == "error") { Sem("Semantic error: Translation error in <Condition>"); return false; }

        int trueBranch = _qt.NXQ + 2;
        _qt.Add("jnz", cond.Name, "null", trueBranch.ToString());
        Print("[Translation]Generating the jump quadruple for true branch of the if statement");
        _qt.Add("j", "null", "null", "0");
        Print("[Translation]Generating the jump quadruple for false branch of the if statement");
        int falsePatch = _qt.LastIndex;

        Match("right bracket");
        Match("keyword then");
        if (!TranslateNestedStatement()) { Sem("Semantic error: Translation error in <Nested statement>"); return false; }

        _qt.UpdateResult(falsePatch, (_qt.NXQ + 1).ToString());
        Print("[Translation]Backfilling the address of false branch of the if statement");
        _qt.Add("j", "null", "null", "0");
        Print("[Translation]Generating the jump quadruple for exit of the if statement");
        int exitPatch = _qt.LastIndex;

        Match("separator semicolon");
        Match("keyword else");
        if (!TranslateNestedStatement()) { Sem("Semantic error: Translation error in <Nested statement>"); return false; }

        _qt.UpdateResult(exitPatch, _qt.NXQ.ToString());
        Print("[Translation]Backfilling the address of exit of the if statement");
        return true;
    }

    private CompIdentifier TranslateLogicExpression()
    {
        Print(" [Syntax]Derivation: <Condition> → <Expression> <Relational Operator> <Expression>");
        var lhs = TranslateExpression();
        if (lhs.Name == "error") { Sem("Semantic error: <Expression> calculation error."); return Error(); }

        if (_cur.Type != "logical operator") { Sem("Syntax error: Missing logical operator."); return Error(); }
        string op = _cur.Value;
        Match("logical operator");

        var rhs = TranslateExpression();
        if (rhs.Name == "error") { Sem("Semantic error: <Expression> calculation error."); return Error(); }

        var tmp = _temps.Create();
        tmp.Type = "bool";
        _qt.Add(op, lhs.Name, rhs.Name, tmp.Name);
        Print("[Translation]Generate quadruple for " + op + " operation.");

        tmp.Value = op switch
        {
            "==" => lhs.Value == rhs.Value ? "true" : "false",
            "!=" => lhs.Value != rhs.Value ? "true" : "false",
            "<"  => lhs.AsInt() <  rhs.AsInt() ? "true" : "false",
            ">"  => lhs.AsInt() >  rhs.AsInt() ? "true" : "false",
            "<=" => lhs.AsInt() <= rhs.AsInt() ? "true" : "false",
            ">=" => lhs.AsInt() >= rhs.AsInt() ? "true" : "false",
            _    => "false"
        };
        return tmp;
    }

    private bool TranslateNestedStatement()
    {
        if (_cur.Type is "identifier" or "keyword if" or "keyword while")
        {
            Print("[Syntax]Derivation: <Nested Statement> → <Statement>");
            if (!TranslateStatement()) { Sem("Semantic error: Translation error for <Statement> in nested statement."); return false; }
            return true;
        }
        if (_cur.Type == "keyword begin")
        {
            Print("[Syntax]Derivation: <Nested Statement> → <Compound Statement>");
            if (!TranslateCompoundStatement()) { Sem("Semantic error: Translation error for <Compound Statement>."); return false; }
            return true;
        }
        return false;
    }

    private bool TranslateCompoundStatement()
    {
        Print("[Syntax]Derivation: <Compound Statement> → begin <Statement Part> end");
        if (!Match("keyword begin"))         { Sem("Syntax error: Missing 'begin'."); return false; }
        if (!TranslateStatementSection())    { Sem("Semantic error: Translation error for <Statement Part> in compound statement."); return false; }
        if (!Match("keyword end"))           { Sem("Syntax error: Missing 'end'."); return false; }
        return true;
    }

    private bool TranslateWhileStatement()
    {
        Print("[Syntax]Derivation: <Loop Statement> → while (<Condition>) do <Nested Statement>");
        int loopStart = _qt.NXQ;
        if (!Match("keyword while"))  { Sem("Syntax error: Missing 'while'."); return false; }
        if (!Match("left bracket"))   { Sem("Syntax error: Missing '('."); return false; }
        var cond = TranslateLogicExpression();
        if (cond.Name == "error")     { Sem("Semantic error: Translation error for <Condition>."); return false; }

        _qt.Add("jnz", cond.Name, "null", (_qt.NXQ + 2).ToString());
        Print("[Translation]Generate quadruple for jumping to start of while statement.");
        _qt.Add("j", "null", "null", "0");
        Print("[Translation]Generate quadruple for jumping to exit of while statement.");
        int exitPatch = _qt.LastIndex;

        if (!Match("right bracket"))  { Sem("Syntax error: Missing ')'."); return false; }
        if (!Match("keyword do"))     { Sem("Syntax error: Missing 'do'."); return false; }
        if (!TranslateNestedStatement()) { Sem("Semantic error: Translation error for nested statement."); return false; }

        _qt.Add("j", "null", "null", loopStart.ToString());
        Print("[Translation]Generate quadruple for jumping back to the beginning of while statement.");
        _qt.UpdateResult(exitPatch, _qt.NXQ.ToString());
        Print("[Translation]Backpatch the exit of while statement.");
        return true;
    }

    private static CompIdentifier Error() => new("error") { Type = "error", Value = "error" };

    // ── UI refresh ───────────────────────────────────────────────────────────

    private void RefreshUI()
    {
        // Stats
        StatErrors.Text    = _errCount.ToString();
        StatTokens.Text    = _tokItems.Count.ToString();
        StatArtifacts.Text = _qt.NXQ.ToString();

        // Tokens tab
        TokensList.ItemsSource = null;
        TokensList.ItemsSource = _tokItems;

        // Parse log tab
        ParseLogList.ItemsSource = null;
        ParseLogList.ItemsSource = _log;

        // Quads tab
        QuadsList.ItemsSource = null;
        QuadsList.ItemsSource = _qt.Dump().ToList();

        // Symbols tab
        SymbolGrid.ItemsSource = _idents.GetAll()
            .Select(i => new IdentifierEntry { Name = i.Name, Type = i.Type, Value = i.Value })
            .ToList();
        ConstsList.ItemsSource = _consts.GetAll().ToList();
        TempsList.ItemsSource  = _temps.GetAll().ToList();

        // Errors tab — collect error lines from log + semantic output
        var errorLines = _log.Where(s => s.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                                      && !s.StartsWith("[Syntax]", StringComparison.OrdinalIgnoreCase))
            .Concat(_sem.Where(s => s.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0))
            .ToList();
        ErrorsList.ItemsSource = null;
        ErrorsList.ItemsSource = errorLines;

        // Summary tab
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Tokens   : {_tokItems.Count}");
        sb.AppendLine($"Errors   : {_errCount}");
        sb.AppendLine($"Quads    : {_qt.NXQ}");
        sb.AppendLine($"Idents   : {_idents.GetAll().Count()}");
        sb.AppendLine($"Consts   : {_consts.GetAll().Count()}");
        sb.AppendLine($"Temps    : {_temps.GetAll().Count()}");
        if (_sem.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Semantic output:");
            foreach (var s in _sem) sb.AppendLine("  " + s);
        }
        SummaryText.Text = sb.ToString();
    }
}
