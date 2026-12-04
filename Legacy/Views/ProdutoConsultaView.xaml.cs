using System;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class ProdutoConsultaView : UserControl
{
    public ProdutoConsultaView()
    {
        InitializeComponent();
    }

    public async void PrepararAbertura(string? filtroInicial = null, bool pesquisarImediato = true)
    {
        if (DataContext is not ProdutoConsultaViewModel vm) return;

        vm.FiltroTexto = filtroInicial ?? string.Empty;
        await vm.PesquisarImediatoAsync();

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (DgdProdutos.Items.Count > 0 && pesquisarImediato)
            {
                DgdProdutos.SelectedIndex = 0;
                DgdProdutos.Focus();
            }
            else
            {
                TxtFiltro.Focus();
                TxtFiltro.SelectAll();
            }
        }));
    }

    private void TxtFiltro_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && DgdProdutos.Items.Count > 0)
        {
            if (DgdProdutos.SelectedIndex < 0) DgdProdutos.SelectedIndex = 0;
            DgdProdutos.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && DataContext is ProdutoConsultaViewModel vm)
        {
            vm.PesquisarCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void DgdProdutos_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ProdutoConsultaViewModel vm)
        {
            if (vm.ConfirmarSelecaoCommand.CanExecute(null))
                vm.ConfirmarSelecaoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void DgdProdutos_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ProdutoConsultaViewModel vm && vm.ConfirmarSelecaoCommand.CanExecute(null))
            vm.ConfirmarSelecaoCommand.Execute(null);
    }
}
