using ClosedXML.Excel;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace UP_MATMOD.pages
{
    public partial class SimplexPage : Page
    {
        private int _n; // переменных
        private int _m; // ограничений

        private TextBox[,] _coefBoxes;
        private TextBox[] _bBoxes;
        private TextBox[] _cBoxes;
        private ComboBox[] _signBoxes;

        private double[,] _A;
        private double[] _b;
        private double[] _c;
        private string[] _sign; // "<=", ">=", "="
        private bool _isMax;

        private const double M = 1e6;   // штраф для искусственных переменных
        private const double EPS = 1e-6;

        private class TableauSnap
        {
            public string Title;
            public string[] Headers;
            public string[] Basis;
            public double[,] Values;   // последняя строка - F-строка
            public double[] Ratios;    // симплексные отношения (null, если не ищем)
            public int PivotRow = -1, PivotCol = -1;
        }

        private readonly List<TableauSnap> _snaps = new List<TableauSnap>();

        public SimplexPage()
        {
            InitializeComponent();
        }

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TBVars.Text, out _n) || _n < 1 || _n > 10)
            {
                MessageBox.Show("Введите число переменных — целое от 1 до 10.",
                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(TBCons.Text, out _m) || _m < 1 || _m > 10)
            {
                MessageBox.Show("Введите число ограничений — целое от 1 до 10.",
                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            BuildInputGrid();
            TbAnswer.Text = "";
            TablesPanel.Children.Clear();
            _snaps.Clear();
        }

        private void BuildInputGrid()
        {
            InputGrid.Children.Clear();
            InputGrid.RowDefinitions.Clear();
            InputGrid.ColumnDefinitions.Clear();

            InputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(95) });
            for (int j = 0; j < _n; j++)
                InputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            InputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            InputGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });

            for (int i = 0; i < _m + 2; i++)
                InputGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(35) });

            InputGrid.Children.Add(MakeLabel("Ограничение", 0, 0));
            for (int j = 0; j < _n; j++) InputGrid.Children.Add(MakeLabel($"x{j + 1}", 0, j + 1));
            InputGrid.Children.Add(MakeLabel("Знак", 0, _n + 1));
            InputGrid.Children.Add(MakeLabel("b", 0, _n + 2));

            _coefBoxes = new TextBox[_m, _n];
            _bBoxes = new TextBox[_m];
            _signBoxes = new ComboBox[_m];
            _cBoxes = new TextBox[_n];

            for (int i = 0; i < _m; i++)
            {
                InputGrid.Children.Add(MakeLabel($"Огр. {i + 1}", i + 1, 0));
                for (int j = 0; j < _n; j++)
                {
                    _coefBoxes[i, j] = MakeBox();
                    Grid.SetRow(_coefBoxes[i, j], i + 1);
                    Grid.SetColumn(_coefBoxes[i, j], j + 1);
                    InputGrid.Children.Add(_coefBoxes[i, j]);
                }

                _signBoxes[i] = new ComboBox
                {
                    Margin = new Thickness(2),
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                _signBoxes[i].Items.Add("≤");
                _signBoxes[i].Items.Add("≥");
                _signBoxes[i].Items.Add("=");
                _signBoxes[i].SelectedIndex = 0;
                Grid.SetRow(_signBoxes[i], i + 1);
                Grid.SetColumn(_signBoxes[i], _n + 1);
                InputGrid.Children.Add(_signBoxes[i]);

                _bBoxes[i] = MakeBox();
                _bBoxes[i].Background = new SolidColorBrush(Color.FromRgb(240, 210, 210));
                Grid.SetRow(_bBoxes[i], i + 1);
                Grid.SetColumn(_bBoxes[i], _n + 2);
                InputGrid.Children.Add(_bBoxes[i]);
            }

            InputGrid.Children.Add(MakeLabel("Целевая F", _m + 1, 0));
            for (int j = 0; j < _n; j++)
            {
                _cBoxes[j] = MakeBox();
                _cBoxes[j].Background = new SolidColorBrush(Color.FromRgb(210, 230, 210));
                Grid.SetRow(_cBoxes[j], _m + 1);
                Grid.SetColumn(_cBoxes[j], j + 1);
                InputGrid.Children.Add(_cBoxes[j]);
            }
            InputGrid.Children.Add(MakeLabel("", _m + 1, _n + 1));
            InputGrid.Children.Add(MakeLabel("", _m + 1, _n + 2));
        }

        private Label MakeLabel(string text, int row, int col)
        {
            var lbl = new Label
            {
                Content = text,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(114, 47, 55))
            };
            Grid.SetRow(lbl, row);
            Grid.SetColumn(lbl, col);
            return lbl;
        }

        private TextBox MakeBox()
        {
            return new TextBox
            {
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2)
            };
        }

        private bool ReadData()
        {
            _isMax = CbGoal.SelectedIndex == 0;
            _A = new double[_m, _n];
            _b = new double[_m];
            _c = new double[_n];
            _sign = new string[_m];

            for (int i = 0; i < _m; i++)
            {
                for (int j = 0; j < _n; j++)
                {
                    if (!double.TryParse(_coefBoxes[i, j].Text, out _A[i, j]))
                    {
                        MessageBox.Show($"Не заполнен или неверно введён коэффициент при x{j + 1} в ограничении {i + 1}.",
                            "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return false;
                    }
                }

                if (!double.TryParse(_bBoxes[i].Text, out _b[i]))
                {
                    MessageBox.Show($"Не заполнена правая часть ограничения {i + 1}.",
                        "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }

                _sign[i] = _signBoxes[i].SelectedIndex == 0 ? "<="
                         : _signBoxes[i].SelectedIndex == 1 ? ">=" : "=";
            }

            for (int j = 0; j < _n; j++)
            {
                if (!double.TryParse(_cBoxes[j].Text, out _c[j]))
                {
                    MessageBox.Show($"Не заполнен коэффициент c{j + 1} в целевой функции.",
                        "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            return true;
        }

        private void BtnSolve_Click(object sender, RoutedEventArgs e)
        {
            if (_n == 0 || _m == 0)
            {
                MessageBox.Show("Сначала создайте таблицу.", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!ReadData()) return;

            // Если b отрицательное - умножаем строку на -1 и меняем знак
            for (int i = 0; i < _m; i++)
            {
                if (_b[i] < -EPS)
                {
                    _b[i] = -_b[i];
                    for (int j = 0; j < _n; j++) _A[i, j] = -_A[i, j];
                    if (_sign[i] == "<=") _sign[i] = ">=";
                    else if (_sign[i] == ">=") _sign[i] = "<=";
                }
            }

            // Считаем дополнительные столбцы
            int nSlack = 0, nArt = 0;
            foreach (var s in _sign)
            {
                if (s != "=") nSlack++;
                if (s != "<=") nArt++;
            }
            int total = _n + nSlack + nArt;

            var names = new List<string>();
            for (int j = 0; j < _n; j++) names.Add($"x{j + 1}");
            for (int k = 0; k < nSlack; k++) names.Add($"s{k + 1}");
            for (int k = 0; k < nArt; k++) names.Add($"a{k + 1}");

            var slackCol = new int[_m];
            var artCol = new int[_m];
            var artCols = new List<int>();
            int sc = 0, ac = 0;
            for (int i = 0; i < _m; i++)
            {
                slackCol[i] = -1; artCol[i] = -1;
                if (_sign[i] != "=") slackCol[i] = _n + sc++;
                if (_sign[i] != "<=") { artCol[i] = _n + nSlack + ac++; artCols.Add(artCol[i]); }
            }

            // Строим начальную таблицу
            var tab = new double[_m + 1, total + 1];
            var basis = new string[_m];

            for (int i = 0; i < _m; i++)
            {
                for (int j = 0; j < _n; j++) tab[i, j] = _A[i, j];

                if (_sign[i] == "<=")
                {
                    tab[i, slackCol[i]] = 1;
                    basis[i] = names[slackCol[i]];
                }
                else if (_sign[i] == ">=")
                {
                    tab[i, slackCol[i]] = -1;
                    tab[i, artCol[i]] = 1;
                    basis[i] = names[artCol[i]];
                }
                else
                {
                    tab[i, artCol[i]] = 1;
                    basis[i] = names[artCol[i]];
                }
                tab[i, total] = _b[i];
            }

            // F-строка: для max ставим -c, для min решаем max(-F), т.е. +c
            for (int j = 0; j < _n; j++) tab[_m, j] = _isMax ? -_c[j] : _c[j];
            foreach (int col in artCols) tab[_m, col] = -M;
            // Искусственные переменные базисны - выводим их из F-строки
            for (int i = 0; i < _m; i++)
            {
                if (basis[i].StartsWith("a"))
                {
                    for (int j = 0; j <= total; j++) tab[_m, j] += M * tab[i, j];
                }
            }

            _snaps.Clear();
            AddSnap("Таблица 1 (начальная)", tab, basis, names, null, -1, -1);

            int iter = 1;
            while (iter < 500)
            {
                // Ведущий столбец: самый отрицательный элемент F-строки
                int pc = -1;
                double best = -EPS;
                for (int j = 0; j < total; j++)
                {
                    if (tab[_m, j] < best) { best = tab[_m, j]; pc = j; }
                }
                if (pc == -1) break; // план оптимален

                // Ведущая строка: минимальное симплексное отношение
                int pr = -1;
                double minRatio = double.MaxValue;
                var ratios = new double[_m];
                for (int i = 0; i < _m; i++)
                {
                    if (tab[i, pc] > EPS)
                    {
                        ratios[i] = tab[i, total] / tab[i, pc];
                        if (ratios[i] < minRatio - EPS) { minRatio = ratios[i]; pr = i; }
                    }
                    else ratios[i] = double.NaN;
                }

                if (pr == -1)
                {
                    TbAnswer.Text = "Задача неограничена: оптимального решения нет.";
                    RenderSnaps();
                    return;
                }

                AddSnap($"Таблица {iter} (ведущий элемент выделен)", tab, basis, names, ratios, pr, pc);

                // Пересчёт таблицы
                double piv = tab[pr, pc];
                for (int j = 0; j <= total; j++) tab[pr, j] /= piv;
                for (int i = 0; i <= _m; i++)
                {
                    if (i == pr) continue;
                    double f = tab[i, pc];
                    if (Math.Abs(f) < EPS) continue;
                    for (int j = 0; j <= total; j++) tab[i, j] -= f * tab[pr, j];
                }
                for (int i = 0; i <= _m; i++)
                    for (int j = 0; j <= total; j++)
                        if (Math.Abs(tab[i, j]) < EPS) tab[i, j] = 0;

                basis[pr] = names[pc];
                iter++;
            }

            AddSnap($"Таблица {iter} (оптимальная)", tab, basis, names, null, -1, -1);

            // Вытаскиваем ответ
            var sol = new double[_n];
            for (int j = 0; j < _n; j++)
                for (int i = 0; i < _m; i++)
                    if (basis[i] == names[j]) { sol[j] = tab[i, total]; break; }

            bool infeasible = false;
            for (int i = 0; i < _m; i++)
                if (basis[i].StartsWith("a") && tab[i, total] > EPS) infeasible = true;

            if (infeasible)
            {
                TbAnswer.Text = "Допустимых решений нет (искусственная переменная осталась в базисе).";
            }
            else
            {
                double F = tab[_m, total];
                if (!_isMax) F = -F;

                string ans = $"Оптимальное решение ({(_isMax ? "максимум" : "минимум")}):  ";
                for (int j = 0; j < _n; j++)
                    ans += $"x{j + 1} = {Fmt(sol[j])}   ";
                ans += $"\nЗначение целевой функции: F = {Fmt(F)}";
                TbAnswer.Text = ans;
            }

            RenderSnaps();
        }

        private string Fmt(double v)
        {
            return Math.Abs(v - Math.Round(v)) < EPS
                ? Math.Round(v).ToString()
                : v.ToString("0.####");
        }

        private void AddSnap(string title, double[,] tab, string[] basis,
            List<string> names, double[] ratios, int pr, int pc)
        {
            _snaps.Add(new TableauSnap
            {
                Title = title,
                Headers = names.ToArray(),
                Basis = (string[])basis.Clone(),
                Values = (double[,])tab.Clone(),
                Ratios = ratios != null ? (double[])ratios.Clone() : null,
                PivotRow = pr,
                PivotCol = pc
            });
        }

        private void RenderSnaps()
        {
            TablesPanel.Children.Clear();
            var maroon = new SolidColorBrush(Color.FromRgb(114, 47, 55));

            foreach (var snap in _snaps)
            {
                TablesPanel.Children.Add(new TextBlock
                {
                    Text = snap.Title,
                    FontWeight = FontWeights.Bold,
                    Foreground = maroon,
                    Margin = new Thickness(0, 12, 0, 4)
                });

                int cols = snap.Headers.Length + 2 + (snap.Ratios != null ? 1 : 0);
                var g = new Grid
                {
                    ShowGridLines = true,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 0, 0, 8)
                };
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                for (int c = 0; c < cols - 1; c++)
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
                for (int r = 0; r <= _m + 1; r++)
                    g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(28) });

                // Шапка
                g.Children.Add(MakeCell("Базис", 0, 0, true, null));
                for (int j = 0; j < snap.Headers.Length; j++)
                    g.Children.Add(MakeCell(snap.Headers[j], 0, j + 1, true, null));
                g.Children.Add(MakeCell("b", 0, snap.Headers.Length + 1, true, null));
                if (snap.Ratios != null)
                    g.Children.Add(MakeCell("Отношения", 0, snap.Headers.Length + 2, true, null));

                // Строки
                for (int i = 0; i < _m; i++)
                {
                    g.Children.Add(MakeCell(snap.Basis[i], i + 1, 0, true, null));
                    for (int j = 0; j < snap.Headers.Length; j++)
                    {
                        var hl = (snap.PivotRow == i && snap.PivotCol == j)
                            ? new SolidColorBrush(Color.FromRgb(255, 230, 120)) : null;
                        g.Children.Add(MakeCell(Fmt(snap.Values[i, j]), i + 1, j + 1, false, hl));
                    }
                    g.Children.Add(MakeCell(Fmt(snap.Values[i, snap.Headers.Length]), i + 1,
                        snap.Headers.Length + 1, false, null));
                    if (snap.Ratios != null)
                    {
                        string rText = double.IsNaN(snap.Ratios[i]) ? "—" : Fmt(snap.Ratios[i]);
                        var hl = snap.PivotRow == i ? new SolidColorBrush(Color.FromRgb(255, 230, 120)) : null;
                        g.Children.Add(MakeCell(rText, i + 1, snap.Headers.Length + 2, false, hl));
                    }
                }

                // F-строка
                int fRow = _m + 1;
                g.Children.Add(MakeCell("F-строка", fRow, 0, true, null));
                for (int j = 0; j < snap.Headers.Length; j++)
                    g.Children.Add(MakeCell(Fmt(snap.Values[_m, j]), fRow, j + 1, false, null));
                g.Children.Add(MakeCell(Fmt(snap.Values[_m, snap.Headers.Length]), fRow,
                    snap.Headers.Length + 1, false, null));
                if (snap.Ratios != null)
                    g.Children.Add(MakeCell("", fRow, snap.Headers.Length + 2, false, null));

                TablesPanel.Children.Add(g);
            }
        }

        private TextBlock MakeCell(string text, int row, int col, bool bold, Brush bg)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = bg ?? Brushes.Transparent
            };
            Grid.SetRow(tb, row);
            Grid.SetColumn(tb, col);
            return tb;
        }

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TBVars.Text = "";
            TBCons.Text = "";
            CbGoal.SelectedIndex = 0;
            InputGrid.Children.Clear();
            InputGrid.RowDefinitions.Clear();
            InputGrid.ColumnDefinitions.Clear();
            TablesPanel.Children.Clear();
            TbAnswer.Text = "";
            _snaps.Clear();
            _n = 0;
            _m = 0;
            _A = null; _b = null; _c = null; _sign = null;
            _coefBoxes = null; _bBoxes = null; _cBoxes = null; _signBoxes = null;
        }

        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            if (_n == 0 || _m == 0)
            {
                MessageBox.Show("Сначала создайте таблицу.", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var dlg = new SaveFileDialog
            {
                Filter = "Excel файлы (*.xlsx)|*.xlsx",
                FileName = "Симплекс_метод.xlsx",
                Title = "Сохранить задачу"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                using (var wb = new XLWorkbook())
                {
                    var ws = wb.Worksheets.Add("Данные");
                    ws.Cell(1, 1).Value = "Огр";
                    for (int j = 0; j < _n; j++) ws.Cell(1, j + 2).Value = $"x{j + 1}";
                    ws.Cell(1, _n + 2).Value = "знак";
                    ws.Cell(1, _n + 3).Value = "b";

                    for (int i = 0; i < _m; i++)
                    {
                        ws.Cell(i + 2, 1).Value = $"Огр. {i + 1}";
                        for (int j = 0; j < _n; j++)
                            ws.Cell(i + 2, j + 2).Value = _coefBoxes[i, j].Text;
                        ws.Cell(i + 2, _n + 2).Value = _signBoxes[i].Text;
                        ws.Cell(i + 2, _n + 3).Value = _bBoxes[i].Text;
                    }

                    ws.Cell(_m + 2, 1).Value = "F";
                    for (int j = 0; j < _n; j++) ws.Cell(_m + 2, j + 2).Value = _cBoxes[j].Text;
                    ws.Cell(_m + 2, _n + 2).Value = _isMax ? "max" : "min";

                    if (_snaps.Count > 0)
                    {
                        var wt = wb.Worksheets.Add("Таблицы");
                        int r = 1;
                        foreach (var snap in _snaps)
                        {
                            wt.Cell(r, 1).Value = snap.Title;
                            wt.Cell(r, 1).Style.Font.Bold = true;
                            r++;
                            wt.Cell(r, 1).Value = "Базис";
                            for (int j = 0; j < snap.Headers.Length; j++)
                                wt.Cell(r, j + 2).Value = snap.Headers[j];
                            wt.Cell(r, snap.Headers.Length + 2).Value = "b";
                            r++;
                            for (int i = 0; i < _m; i++)
                            {
                                wt.Cell(r, 1).Value = snap.Basis[i];
                                for (int j = 0; j < snap.Headers.Length; j++)
                                    wt.Cell(r, j + 2).Value = snap.Values[i, j];
                                wt.Cell(r, snap.Headers.Length + 2).Value = snap.Values[i, snap.Headers.Length];
                                r++;
                            }
                            wt.Cell(r, 1).Value = "F-строка";
                            for (int j = 0; j < snap.Headers.Length; j++)
                                wt.Cell(r, j + 2).Value = snap.Values[_m, j];
                            wt.Cell(r, snap.Headers.Length + 2).Value = snap.Values[_m, snap.Headers.Length];
                            r += 2;
                        }
                        wt.Columns().AdjustToContents();
                    }

                    ws.Columns().AdjustToContents();
                    wb.SaveAs(dlg.FileName);
                }
                MessageBox.Show($"Файл сохранен:\n{dlg.FileName}", "Успех",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnImport_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Excel файлы (*.xlsx)|*.xlsx",
                Title = "Открыть файл Excel"
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                using (var wb = new XLWorkbook(dlg.FileName))
                {
                    var ws = wb.Worksheet("Данные") ?? wb.Worksheets.First();

                    int headerRow = -1;
                    for (int r = 1; r <= 20; r++)
                        if (ws.Cell(r, 1).GetString().Trim() == "Огр") { headerRow = r; break; }

                    if (headerRow == -1)
                    {
                        MessageBox.Show("Не найдена таблица (строка с 'Огр'). Используйте формат из экспорта.",
                            "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    int n = 0;
                    for (int c = 2; c <= 30; c++)
                    {
                        string t = ws.Cell(headerRow, c).GetString().Trim();
                        if (t == "знак" || t == "") break;
                        n++;
                    }
                    if (n <= 0)
                    {
                        MessageBox.Show("Не найдено ни одной переменной.", "Ошибка",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    var coefs = new List<double[]>();
                    var rhs = new List<double>();
                    var signs = new List<string>();
                    for (int r = headerRow + 1; r <= headerRow + 50; r++)
                    {
                        string first = ws.Cell(r, 1).GetString().Trim();
                        if (first == "F") break;

                        var row = new double[n];
                        for (int j = 0; j < n; j++)
                        {
                            if (!TryNum(ws.Cell(r, j + 2).Value.ToString(), out row[j]))
                            {
                                MessageBox.Show($"Ошибка чтения коэффициента (строка {r}).",
                                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                                return;
                            }
                        }
                        string sg = ws.Cell(r, n + 2).GetString().Trim();
                        signs.Add(sg.Contains("≤") || sg.Contains("<") ? "<="
                               : sg.Contains("≥") || sg.Contains(">") ? ">=" : "=");

                        if (!TryNum(ws.Cell(r, n + 3).Value.ToString(), out double bv))
                        {
                            MessageBox.Show($"Ошибка чтения b (строка {r}).",
                                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                        rhs.Add(bv);
                        coefs.Add(row);
                    }

                    int m = coefs.Count;
                    if (m <= 0)
                    {
                        MessageBox.Show("Не найдено ни одного ограничения.", "Ошибка",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    var obj = new double[n];
                    for (int j = 0; j < n; j++)
                    {
                        if (!TryNum(ws.Cell(headerRow + m + 1, j + 2).Value.ToString(), out obj[j]))
                        {
                            MessageBox.Show("Ошибка чтения целевой функции.", "Ошибка",
                                MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }
                    string goal = ws.Cell(headerRow + m + 1, n + 2).GetString().Trim().ToLower();

                    TBVars.Text = n.ToString();
                    TBCons.Text = m.ToString();
                    CbGoal.SelectedIndex = goal.Contains("min") ? 1 : 0;
                    BuildInputGrid();

                    for (int i = 0; i < m; i++)
                    {
                        for (int j = 0; j < n; j++) _coefBoxes[i, j].Text = Fmt(coefs[i][j]);
                        _bBoxes[i].Text = Fmt(rhs[i]);
                        _signBoxes[i].SelectedIndex = signs[i] == "<=" ? 0 : signs[i] == ">=" ? 1 : 2;
                    }
                    for (int j = 0; j < n; j++) _cBoxes[j].Text = Fmt(obj[j]);

                    MessageBox.Show($"Загружено: переменных — {n}, ограничений — {m}.",
                        "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось прочитать файл: {ex.Message}\n\nУбедитесь, что файл не открыт в Excel.",
                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private bool TryNum(string s, out double v)
        {
            s = s.Trim();
            return double.TryParse(s, NumberStyles.Any, CultureInfo.InvariantCulture, out v)
                || double.TryParse(s, out v);
        }

    }
}