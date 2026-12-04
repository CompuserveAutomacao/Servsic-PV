using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class PedidoCadastroView : UserControl
{
    public Action? OnSolicitarHistorico { get; set; }

    public PedidoCadastroView()
    {
        InitializeComponent();
    }

    public void FocarCodigoProduto()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TxtCodigoProduto.Focus();
            TxtCodigoProduto.SelectAll();
        }));
    }

    public void FocarQuantidade()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            TxtQuantidade.Focus();
            TxtQuantidade.SelectAll();
        }));
    }

    private void BtnHistorico_Click(object sender, RoutedEventArgs e) => OnSolicitarHistorico?.Invoke();

    private void TxtFiltroCliente_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm)
        {
            vm.BuscarClienteRapidoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void TxtCodigoProduto_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm)
        {
            vm.BuscarProdutoRapidoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void TxtQuantidade_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm)
        {
            vm.AdicionarItemCommand.Execute(null);
            FocarCodigoProduto();
            e.Handled = true;
        }
    }

    private void TxtDescontoItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm)
        {
            vm.AdicionarItemCommand.Execute(null);
            FocarCodigoProduto();
            e.Handled = true;
        }
    }
}
