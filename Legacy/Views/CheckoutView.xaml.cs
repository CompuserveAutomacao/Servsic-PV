using System.Windows.Controls;
using System.Windows.Input;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class CheckoutView : UserControl
{
    public CheckoutView()
    {
        InitializeComponent();
    }

    private void TxtValorInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is CheckoutViewModel vm && vm.AdicionarPagamentoCommand.CanExecute(null))
        {
            vm.AdicionarPagamentoCommand.Execute(null);
            e.Handled = true;
        }
    }
}
