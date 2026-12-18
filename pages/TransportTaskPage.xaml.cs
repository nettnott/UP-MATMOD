using ClosedXML.Excel;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace UP_MATMOD.pages
{
    public partial class TransportTaskPage : Page
    {
        private int _m;
        private int _n;
        private double[,] _costs;
        private double[] _supply;
        private double[] _demand;
        private double[,] _plan;
        private bool _isBalanced;

        private TextBox[,] _costBoxes;
        private TextBox[] _supplyBoxes;
        private TextBox[] _demandBoxes;

        // Маркер свободной клетки (не базисной)
        private const double FREE = -1.0;
        private const double EPS = 1e-6;

        public TransportTaskPage()
        {
            InitializeComponent();
        }

        #region Создание таблицы

        private void BtnCreate_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TBM.Text, out _m) || _m <= 0)
            {
                MessageBox.Show("Введите корректное число поставщиков (целое > 0).", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!int.TryParse(TBN.Text, out _n) || _n <= 0)
            {
                MessageBox.Show("Введите корректное число потребителей (целое > 0).", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            MatrixGrid.Children.Clear();
            MatrixGrid.RowDefinitions.Clear();
            MatrixGrid.ColumnDefinitions.Clear();

            for (int j = 0; j < _n + 2; j++)
                MatrixGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            MatrixGrid.ColumnDefinitions[0].Width = new GridLength(120);
            MatrixGrid.ColumnDefinitions[_n + 1].Width = new GridLength(100);

            for (int i = 0; i < _m + 2; i++)
                MatrixGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(35) });

            _costBoxes = new TextBox[_m, _n];
            _supplyBoxes = new TextBox[_m];
            _demandBoxes = new TextBox[_n];

            MatrixGrid.Children.Add(CreateLabel("Поставщик \\ Потребитель", 0, 0));
            for (int j = 0; j < _n; j++)
                MatrixGrid.Children.Add(CreateLabel($"B{j + 1}", 0, j + 1));
            MatrixGrid.Children.Add(CreateLabel("Запас (a_i)", 0, _n + 1));

            for (int i = 0; i < _m; i++)
            {
                MatrixGrid.Children.Add(CreateLabel($"A{i + 1}", i + 1, 0));
                for (int j = 0; j < _n; j++)
                {
                    _costBoxes[i, j] = CreateTextBox();
                    Grid.SetRow(_costBoxes[i, j], i + 1);
                    Grid.SetColumn(_costBoxes[i, j], j + 1);
                    MatrixGrid.Children.Add(_costBoxes[i, j]);
                }

                _supplyBoxes[i] = CreateTextBox();
                _supplyBoxes[i].Background = new SolidColorBrush(Color.FromRgb(240, 210, 210));
                Grid.SetRow(_supplyBoxes[i], i + 1);
                Grid.SetColumn(_supplyBoxes[i], _n + 1);
                MatrixGrid.Children.Add(_supplyBoxes[i]);
            }

            MatrixGrid.Children.Add(CreateLabel("Потребность (b_j)", _m + 1, 0));
            for (int j = 0; j < _n; j++)
            {
                _demandBoxes[j] = CreateTextBox();
                _demandBoxes[j].Background = new SolidColorBrush(Color.FromRgb(240, 210, 210));
                Grid.SetRow(_demandBoxes[j], _m + 1);
                Grid.SetColumn(_demandBoxes[j], j + 1);
                MatrixGrid.Children.Add(_demandBoxes[j]);
            }

            TbResult.Text = "";
            TbSteps.Text = "";
        }

        private Label CreateLabel(string text, int row, int col)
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

        private TextBox CreateTextBox()
        {
            var tb = new TextBox
            {
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2)
            };
            tb.PreviewKeyDown += TextBox_PreviewKeyDown;
            return tb;
        }

        #endregion

        #region Навигация стрелками

        private void TextBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (!(sender is TextBox current)) return;
            int row = Grid.GetRow(current);
            int col = Grid.GetColumn(current);
            TextBox target = null;

            switch (e.Key)
            {
                case Key.Up:
                    if (row > 0) target = FindTextBox(row - 1, col);
                    break;
                case Key.Down:
                    if (row < _m + 1) target = FindTextBox(row + 1, col);
                    break;
                case Key.Left:
                    if (col > 0) target = FindTextBox(row, col - 1);
                    break;
                case Key.Right:
                    if (col < _n + 1) target = FindTextBox(row, col + 1);
                    break;
                case Key.Enter:
                    if (col < _n + 1) target = FindTextBox(row, col + 1);
                    else if (row < _m + 1) target = FindTextBox(row + 1, 1);
                    break;
                case Key.Tab:
                    return;
            }

            if (target != null)
            {
                e.Handled = true;
                target.Focus();
                target.SelectAll();
            }
        }

        private TextBox FindTextBox(int row, int col)
        {
            foreach (UIElement child in MatrixGrid.Children)
            {
                if (child is TextBox tb && Grid.GetRow(tb) == row && Grid.GetColumn(tb) == col)
                    return tb;
            }
            return null;
        }

        #endregion

        #region Чтение данных

        private bool ReadData()
        {
            _costs = new double[_m, _n];
            _supply = new double[_m];
            _demand = new double[_n];

            for (int i = 0; i < _m; i++)
            {
                for (int j = 0; j < _n; j++)
                {
                    if (!double.TryParse(_costBoxes[i, j].Text, out _costs[i, j]))
                    {
                        MessageBox.Show($"Не заполнена или неверно заполнена стоимость в клетке A{i + 1}-B{j + 1}.",
                            "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return false;
                    }
                }

                if (!double.TryParse(_supplyBoxes[i].Text, out _supply[i]) || _supply[i] < 0)
                {
                    MessageBox.Show($"Неверно заполнен запас поставщика A{i + 1}.",
                        "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            for (int j = 0; j < _n; j++)
            {
                if (!double.TryParse(_demandBoxes[j].Text, out _demand[j]) || _demand[j] < 0)
                {
                    MessageBox.Show($"Неверно заполнена потребность потребителя B{j + 1}.",
                        "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return false;
                }
            }

            return true;
        }

        #endregion

        #region Сбалансированность

        private void CheckBalance()
        {
            double sumSupply = _supply.Sum();
            double sumDemand = _demand.Sum();

            if (Math.Abs(sumSupply - sumDemand) < EPS)
            {
                _isBalanced = true;
            }
            else
            {
                _isBalanced = false;
                if (sumSupply > sumDemand)
                {
                    double diff = sumSupply - sumDemand;
                    Array.Resize(ref _demand, _n + 1);
                    _demand[_n] = diff;
                    var newCosts = new double[_m, _n + 1];
                    for (int i = 0; i < _m; i++)
                        for (int j = 0; j < _n; j++)
                            newCosts[i, j] = _costs[i, j];
                    _costs = newCosts;
                    _n++;
                }
                else
                {
                    double diff = sumDemand - sumSupply;
                    Array.Resize(ref _supply, _m + 1);
                    _supply[_m] = diff;
                    var newCosts = new double[_m + 1, _n];
                    for (int i = 0; i < _m; i++)
                        for (int j = 0; j < _n; j++)
                            newCosts[i, j] = _costs[i, j];
                    _costs = newCosts;
                    _m++;
                }
            }
        }

        #endregion

        #region Метод северо-западного угла

        private double[,] NorthWestCorner()
        {
            // Инициализируем ВСЕ клетки как свободные (-1)
            double[,] plan = new double[_m, _n];
            for (int row = 0; row < _m; row++)
            {
                for (int col = 0; col < _n; col++)
                {
                    plan[row, col] = FREE;
                }
            }

            double[] s = (double[])_supply.Clone();
            double[] d = (double[])_demand.Clone();

            int i = 0, j = 0;
            while (i < _m && j < _n)
            {
                double x = Math.Min(s[i], d[j]);
                plan[i, j] = x; // базисная клетка
                s[i] -= x;
                d[j] -= x;

                bool rowDone = s[i] < EPS;
                bool colDone = d[j] < EPS;

                if (rowDone && colDone)
                {
                    // Вырожденность: обнуляются и строка, и столбец
                    if (i < _m - 1)
                    {
                        i++;
                        plan[i, j] = 0; // нулевая базисная клетка
                    }
                    else if (j < _n - 1)
                    {
                        j++;
                        plan[i, j] = 0;
                    }
                    else break;
                }
                else if (rowDone) i++;
                else j++;
            }

            return plan;
        }
        #endregion

        #region Метод минимальных элементов

        private double[,] MinCostMethod()
        {
            double[,] plan = new double[_m, _n];
            for (int i = 0; i < _m; i++)
                for (int j = 0; j < _n; j++)
                    plan[i, j] = FREE;

            double[] s = (double[])_supply.Clone();
            double[] d = (double[])_demand.Clone();
            bool[,] used = new bool[_m, _n];

            while (true)
            {
                double minCost = double.MaxValue;
                int minI = -1, minJ = -1;

                for (int i = 0; i < _m; i++)
                    for (int j = 0; j < _n; j++)
                        if (!used[i, j] && s[i] > EPS && d[j] > EPS)
                            if (_costs[i, j] < minCost)
                            {
                                minCost = _costs[i, j];
                                minI = i;
                                minJ = j;
                            }

                if (minI == -1) break;

                double x = Math.Min(s[minI], d[minJ]);
                plan[minI, minJ] = x;
                s[minI] -= x;
                d[minJ] -= x;

                if (s[minI] < EPS && d[minJ] < EPS)
                {
                    used[minI, minJ] = true;
                    AddDegenerateCell(plan, s, d, used);
                }
                else if (s[minI] < EPS)
                {
                    for (int j = 0; j < _n; j++) used[minI, j] = true;
                }
                else
                {
                    for (int i = 0; i < _m; i++) used[i, minJ] = true;
                }
            }

            return plan;
        }

        private void AddDegenerateCell(double[,] plan, double[] s, double[] d, bool[,] used)
        {
            double minCost = double.MaxValue;
            int bestI = -1, bestJ = -1;
            for (int i = 0; i < _m; i++)
                for (int j = 0; j < _n; j++)
                    if (!used[i, j] && s[i] >= -EPS && d[j] >= -EPS)
                        if (_costs[i, j] < minCost)
                        {
                            minCost = _costs[i, j];
                            bestI = i;
                            bestJ = j;
                        }
            if (bestI >= 0)
            {
                plan[bestI, bestJ] = 0;
                used[bestI, bestJ] = true;
            }
        }

        #endregion

        #region Метод потенциалов

        private (double[,] plan, string steps) PotentialMethod(double[,] initialPlan)
        {
            string steps = "";
            double[,] plan = (double[,])initialPlan.Clone();
            int maxIter = 100;
            int iter = 0;

            while (iter < maxIter)
            {
                iter++;
                steps += $"\n--- Итерация {iter} ---\n";

                // 1. Собираем базисные клетки (plan >= 0, т.е. не FREE)
                var basis = new List<(int i, int j)>();
                for (int i = 0; i < _m; i++)
                    for (int j = 0; j < _n; j++)
                        if (plan[i, j] >= -EPS) // >= 0 с учётом погрешности
                            basis.Add((i, j));

                // 2. Устраняем вырожденность: нужно ровно m+n-1 базисных клеток
                int required = _m + _n - 1;
                if (basis.Count < required)
                {
                    steps += $"Вырожденный план: {basis.Count} базисных из {required}. Добавляем нулевые.\n";
                    while (basis.Count < required)
                    {
                        bool added = false;
                        for (int i = 0; i < _m && !added; i++)
                        {
                            for (int j = 0; j < _n && !added; j++)
                            {
                                if (plan[i, j] < -EPS) // свободная клетка
                                {
                                    plan[i, j] = 0;
                                    basis.Add((i, j));
                                    added = true;
                                }
                            }
                        }
                        if (!added) break;
                    }
                }

                // 3. Считаем потенциалы: u[i] + v[j] = costs[i,j] для базисных клеток
                double[] u = new double[_m];
                double[] v = new double[_n];
                bool[] uSet = new bool[_m];
                bool[] vSet = new bool[_n];

                u[0] = 0;
                uSet[0] = true;

                bool changed = true;
                int safety = 0;
                while (changed && safety < 1000)
                {
                    changed = false;
                    safety++;
                    foreach (var (i, j) in basis)
                    {
                        if (uSet[i] && !vSet[j])
                        {
                            v[j] = _costs[i, j] - u[i];
                            vSet[j] = true;
                            changed = true;
                        }
                        else if (vSet[j] && !uSet[i])
                        {
                            u[i] = _costs[i, j] - v[j];
                            uSet[i] = true;
                            changed = true;
                        }
                    }
                }

                steps += "Потенциалы u: [" + string.Join(", ", u.Select(x => x.ToString("F2"))) + "]\n";
                steps += "Потенциалы v: [" + string.Join(", ", v.Select(x => x.ToString("F2"))) + "]\n";

                // 4. Проверяем оптимальность для СВОБОДНЫХ клеток
                double minDelta = 0;
                int bestI = -1, bestJ = -1;

                for (int i = 0; i < _m; i++)
                {
                    for (int j = 0; j < _n; j++)
                    {
                        if (plan[i, j] < -EPS) // только свободные клетки
                        {
                            double delta = _costs[i, j] - u[i] - v[j];
                            if (delta < minDelta - EPS)
                            {
                                minDelta = delta;
                                bestI = i;
                                bestJ = j;
                            }
                        }
                    }
                }

                if (bestI == -1)
                {
                    steps += "План оптимален!\n";
                    break;
                }

                steps += $"Вводим клетку ({bestI + 1},{bestJ + 1}) с Δ={minDelta:F2}\n";

                // 5. Строим цикл
                var cycle = BuildCycle(plan, bestI, bestJ);
                if (cycle == null)
                {
                    steps += "Не удалось построить цикл!\n";
                    break;
                }

                steps += "Цикл: " + string.Join(" -> ", cycle.Select(c => $"({c.i + 1},{c.j + 1})")) + "\n";

                // 6. Находим min в "-" клетках (нечётные индексы: 1, 3, 5...)
                double minVal = double.MaxValue;
                for (int k = 1; k < cycle.Count; k += 2)
                {
                    var (ci, cj) = cycle[k];
                    if (plan[ci, cj] < minVal)
                        minVal = plan[ci, cj];
                }

                steps += $"Сдвиг θ = {minVal:F2}\n";

                // 7. Перераспределяем
                for (int k = 0; k < cycle.Count; k++)
                {
                    var (ci, cj) = cycle[k];
                    if (k % 2 == 0)
                        plan[ci, cj] += minVal;
                    else
                        plan[ci, cj] -= minVal;
                }

                // Клетка, ставшая нулевой в "-" позиции, становится свободной (FREE)
                // чтобы количество базисных клеток оставалось m+n-1
                bool removedOne = false;
                for (int k = 1; k < cycle.Count; k += 2)
                {
                    var (ci, cj) = cycle[k];
                    if (!removedOne && plan[ci, cj] < EPS)
                    {
                        plan[ci, cj] = FREE;
                        removedOne = true;
                        break;
                    }
                }
            }

            // Заменяем оставшиеся FREE на 0 для чистого вывода
            for (int i = 0; i < _m; i++)
                for (int j = 0; j < _n; j++)
                    if (plan[i, j] < -EPS)
                        plan[i, j] = 0;

            return (plan, steps);
        }

        #endregion

        #region Построение цикла

        private List<(int i, int j)> BuildCycle(double[,] plan, int startI, int startJ)
        {
            var cycle = new List<(int i, int j)> { (startI, startJ) };
            var visited = new HashSet<(int, int)> { (startI, startJ) };

            // Пробуем начать движение по строке и по столбцу
            if (FindCycle(plan, cycle, visited, startI, startJ, 0))
                return cycle;

            cycle.Clear();
            cycle.Add((startI, startJ));
            visited.Clear();
            visited.Add((startI, startJ));

            if (FindCycle(plan, cycle, visited, startI, startJ, 1))
                return cycle;

            return null;
        }

        private bool FindCycle(double[,] plan, List<(int i, int j)> cycle,
            HashSet<(int, int)> visited, int startI, int startJ, int direction)
        {
            var last = cycle[cycle.Count - 1];

            // Замыкание цикла: вернулись в стартовую клетку
            if (cycle.Count >= 4 && cycle.Count % 2 == 0)
            {
                if (direction == 0 && last.i == startI) return true;
                if (direction == 1 && last.j == startJ) return true;
            }

            foreach (int idx in GetBasisIndices(plan, last.i, last.j, direction))
            {
                int ni, nj;
                if (direction == 0) { ni = last.i; nj = idx; }
                else { ni = idx; nj = last.j; }

                if (visited.Contains((ni, nj))) continue;

                cycle.Add((ni, nj));
                visited.Add((ni, nj));

                if (FindCycle(plan, cycle, visited, startI, startJ, 1 - direction))
                    return true;

                cycle.RemoveAt(cycle.Count - 1);
                visited.Remove((ni, nj));
            }

            return false;
        }

        // Возвращает индексы базисных клеток в той же строке/столбце
        private List<int> GetBasisIndices(double[,] plan, int row, int col, int direction)
        {
            var result = new List<int>();
            if (direction == 0)
            {
                for (int j = 0; j < _n; j++)
                    if (j != col && plan[row, j] >= -EPS)
                        result.Add(j);
            }
            else
            {
                for (int i = 0; i < _m; i++)
                    if (i != row && plan[i, col] >= -EPS)
                        result.Add(i);
            }
            return result;
        }

        #endregion

        #region Расчёт

        private void BtnCalculate_Click(object sender, RoutedEventArgs e)
        {
            if (_m == 0 || _n == 0)
            {
                MessageBox.Show("Сначала создайте таблицу.", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!ReadData()) return;
            CheckBalance();

            double[,] initialPlan;
            string method = "";

            if (RbNorthWest.IsChecked == true)
            {
                initialPlan = NorthWestCorner();
                method = "Северо-западный угол";
            }
            else if (RbMinCost.IsChecked == true)
            {
                initialPlan = MinCostMethod();
                method = "Минимальные элементы";
            }
            else
            {
                initialPlan = NorthWestCorner();
                method = "Метод потенциалов (начальный план - СЗУ)";
            }

            double[,] finalPlan;
            string steps = "";

            if (RbPotential.IsChecked == true)
            {
                var result = PotentialMethod(initialPlan);
                finalPlan = result.plan;
                steps = result.steps;
            }
            else
            {
                finalPlan = initialPlan;
                // Заменяем FREE на 0 для отображения
                for (int i = 0; i < _m; i++)
                    for (int j = 0; j < _n; j++)
                        if (finalPlan[i, j] < -EPS)
                            finalPlan[i, j] = 0;
            }

            _plan = finalPlan;

            double totalCost = 0;
            for (int i = 0; i < _m; i++)
                for (int j = 0; j < _n; j++)
                    if (finalPlan[i, j] > EPS)
                        totalCost += _costs[i, j] * finalPlan[i, j];

            string resultText = $"Метод: {method}\n";
            if (!_isBalanced)
                resultText += "(Задача была несбалансированной, добавлен фиктивный поставщик/потребитель)\n";
            resultText += $"\nОптимальная стоимость перевозок: {totalCost:F2}\n\n";
            resultText += "План перевозок:\n";

            for (int i = 0; i < _m; i++)
            {
                for (int j = 0; j < _n; j++)
                {
                    if (finalPlan[i, j] > EPS)
                        resultText += $"  A{i + 1} → B{j + 1}: {finalPlan[i, j]:F1} (стоимость {_costs[i, j]:F1})\n";
                }
            }

            TbResult.Text = resultText;
            TbSteps.Text = steps;
        }

        #endregion

        #region Очистка

        private void BtnClear_Click(object sender, RoutedEventArgs e)
        {
            TBM.Text = "";
            TBN.Text = "";
            MatrixGrid.Children.Clear();
            MatrixGrid.RowDefinitions.Clear();
            MatrixGrid.ColumnDefinitions.Clear();
            TbResult.Text = "";
            TbSteps.Text = "";
            _m = 0;
            _n = 0;
            _costs = null;
            _supply = null;
            _demand = null;
            _plan = null;
            _costBoxes = null;
            _supplyBoxes = null;
            _demandBoxes = null;
        }

        #endregion

        #region Экспорт в Excel

        private void BtnExport_Click(object sender, RoutedEventArgs e)
        {
            if (_plan == null)
            {
                MessageBox.Show("Сначала выполните расчет.", "Внимание",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var saveDialog = new SaveFileDialog
            {
                Filter = "Excel файлы (*.xlsx)|*.xlsx",
                FileName = "Транспортная_задача.xlsx",
                Title = "Сохранить результат"
            };

            if (saveDialog.ShowDialog() != true) return;

            try
            {
                using (var workbook = new XLWorkbook())
                {
                    var ws = workbook.Worksheets.Add("Результат");

                    ws.Cell(1, 1).Value = "Решение транспортной задачи";
                    ws.Cell(1, 1).Style.Font.Bold = true;
                    ws.Cell(1, 1).Style.Font.FontSize = 14;

                    ws.Cell(3, 1).Value = "Матрица стоимостей:";
                    ws.Cell(3, 1).Style.Font.Bold = true;

                    ws.Cell(4, 1).Value = "A\\B";
                    for (int j = 0; j < _n; j++)
                        ws.Cell(4, j + 2).Value = $"B{j + 1}";
                    ws.Cell(4, _n + 2).Value = "Запас";

                    for (int i = 0; i < _m; i++)
                    {
                        ws.Cell(i + 5, 1).Value = $"A{i + 1}";
                        for (int j = 0; j < _n; j++)
                            ws.Cell(i + 5, j + 2).Value = _costs[i, j];
                        ws.Cell(i + 5, _n + 2).Value = _supply[i];
                    }

                    ws.Cell(_m + 5, 1).Value = "Потребность";
                    for (int j = 0; j < _n; j++)
                        ws.Cell(_m + 5, j + 2).Value = _demand[j];

                    int startRow = _m + 7;
                    ws.Cell(startRow, 1).Value = "Оптимальный план перевозок:";
                    ws.Cell(startRow, 1).Style.Font.Bold = true;

                    ws.Cell(startRow + 1, 1).Value = "A\\B";
                    for (int j = 0; j < _n; j++)
                        ws.Cell(startRow + 1, j + 2).Value = $"B{j + 1}";

                    for (int i = 0; i < _m; i++)
                    {
                        ws.Cell(startRow + 2 + i, 1).Value = $"A{i + 1}";
                        for (int j = 0; j < _n; j++)
                            if (_plan[i, j] > EPS)
                                ws.Cell(startRow + 2 + i, j + 2).Value = _plan[i, j];
                    }

                    double totalCost = 0;
                    for (int i = 0; i < _m; i++)
                        for (int j = 0; j < _n; j++)
                            if (_plan[i, j] > EPS)
                                totalCost += _costs[i, j] * _plan[i, j];

                    ws.Cell(startRow + _m + 3, 1).Value = "Итоговая стоимость:";
                    ws.Cell(startRow + _m + 3, 1).Style.Font.Bold = true;
                    ws.Cell(startRow + _m + 3, 2).Value = totalCost;

                    ws.Columns().AdjustToContents();
                    workbook.SaveAs(saveDialog.FileName);
                }

                MessageBox.Show($"Файл сохранен:\n{saveDialog.FileName}", "Успех",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка: {ex.Message}", "Ошибка",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion

        #region Импорт из Excel

        private void BtnImport_Click(object sender, RoutedEventArgs e)
        {
            var openDialog = new OpenFileDialog
            {
                Filter = "Excel файлы (*.xlsx)|*.xlsx",
                Title = "Открыть файл Excel"
            };

            if (openDialog.ShowDialog() != true) return;

            try
            {
                using (var workbook = new XLWorkbook(openDialog.FileName))
                {
                    var ws = workbook.Worksheets.First();

                    int headerRow = -1;
                    for (int r = 1; r <= 20; r++)
                    {
                        string firstCell = ws.Cell(r, 1).GetString().Trim();
                        if (firstCell == "A\\B")
                        {
                            headerRow = r;
                            break;
                        }
                    }

                    if (headerRow == -1)
                    {
                        MessageBox.Show("В файле не найдена таблица (строка с 'A\\B').\nИспользуйте формат из экспорта.",
                            "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    int n = 0;
                    for (int c = 2; c <= 50; c++)
                    {
                        string cell = ws.Cell(headerRow, c).GetString().Trim();
                        if (cell == "Запас" || cell == "Запасы" || cell == "") break;
                        n++;
                    }

                    if (n <= 0)
                    {
                        MessageBox.Show("Не найдено ни одного потребителя.", "Ошибка",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    int m = 0;
                    for (int r = headerRow + 1; r <= headerRow + 50; r++)
                    {
                        string cell = ws.Cell(r, 1).GetString().Trim();
                        if (cell == "Потребность" || cell == "Потребности" || cell == "") break;
                        m++;
                    }

                    if (m <= 0)
                    {
                        MessageBox.Show("Не найдено ни одного поставщика.", "Ошибка",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    double[,] costs = new double[m, n];
                    double[] supply = new double[m];
                    double[] demand = new double[n];

                    for (int i = 0; i < m; i++)
                    {
                        for (int j = 0; j < n; j++)
                        {
                            var cellVal = ws.Cell(headerRow + 1 + i, 2 + j).Value;
                            if (!double.TryParse(cellVal.ToString(), out costs[i, j]))
                            {
                                MessageBox.Show($"Ошибка чтения стоимости в строке {headerRow + 1 + i}, столбце {2 + j}.",
                                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                                return;
                            }
                        }

                        var supVal = ws.Cell(headerRow + 1 + i, 2 + n).Value;
                        if (!double.TryParse(supVal.ToString(), out supply[i]))
                        {
                            MessageBox.Show($"Ошибка чтения запаса в строке {headerRow + 1 + i}.",
                                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }

                    for (int j = 0; j < n; j++)
                    {
                        var demVal = ws.Cell(headerRow + 1 + m, 2 + j).Value;
                        if (!double.TryParse(demVal.ToString(), out demand[j]))
                        {
                            MessageBox.Show($"Ошибка чтения потребности в столбце {2 + j}.",
                                "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }

                    TBM.Text = m.ToString();
                    TBN.Text = n.ToString();
                    BtnCreate_Click(sender, e);

                    for (int i = 0; i < m; i++)
                    {
                        for (int j = 0; j < n; j++)
                            _costBoxes[i, j].Text = costs[i, j].ToString();
                        _supplyBoxes[i].Text = supply[i].ToString();
                    }

                    for (int j = 0; j < n; j++)
                        _demandBoxes[j].Text = demand[j].ToString();

                    MessageBox.Show($"Импортировано: поставщиков — {m}, потребителей — {n}.",
                        "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Не удалось прочитать файл: {ex.Message}\n\nУбедитесь, что файл не открыт в Excel.",
                    "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        #endregion
    }
}