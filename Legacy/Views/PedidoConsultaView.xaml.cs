using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class PedidoConsultaView : UserControl
{
    public Action? OnVoltarAoPedido { get; set; }

    public PedidoConsultaView()
    {
        InitializeComponent();
    }

    private void BtnVoltar_Click(object sender, RoutedEventArgs e) => OnVoltarAoPedido?.Invoke();

    private void TxtFiltro_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoConsultaViewModel vm)
        {
            vm.PesquisarCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void DgdPedidos_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is PedidoConsultaViewModel vm && vm.EditarCommand.CanExecute(null))
            vm.EditarCommand.Execute(null);
    }
}
