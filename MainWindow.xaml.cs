using System.Windows;
using UP_MATMOD.pages;

namespace UP_MATMOD
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            MainFrame.Navigate(new TransportTaskPage());
        }

        private void BtnTransport_Click(object sender, RoutedEventArgs e)
        {
            MainFrame.Navigate(new TransportTaskPage());
        }

        private void BtnSimplex_Click(object sender, RoutedEventArgs e)
        {
            MainFrame.Navigate(new SimplexPage());
        }
    }
}