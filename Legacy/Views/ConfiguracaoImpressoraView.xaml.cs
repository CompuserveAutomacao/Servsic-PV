using System.Windows;
using System.Windows.Controls;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class ConfiguracaoImpressoraView : UserControl
{
    public ConfiguracaoImpressoraView()
    {
        InitializeComponent();
    }

    private void BtnFechar_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is ConfiguracaoImpressoraViewModel vm)
            vm.IsOpen = false;
    }
}
