using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class ClienteConsultaView : UserControl
{
    public ClienteConsultaView()
    {
        InitializeComponent();
    }

    public async void PrepararAbertura(string? filtroInicial = null)
    {
        if (DataContext is not ClienteConsultaViewModel vm) return;

        vm.Abrir(filtroInicial);
        await vm.PesquisarAsync();

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
        {
            if (DgdClientes.Items.Count > 0)
            {
                DgdClientes.SelectedIndex = 0;
                DgdClientes.Focus();
            }
            else
            {
                TxtFiltro.Focus();
            }
        }));
    }

    private void TxtFiltro_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && DgdClientes.Items.Count > 0)
        {
            if (DgdClientes.SelectedIndex < 0) DgdClientes.SelectedIndex = 0;
            DgdClientes.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && DataContext is ClienteConsultaViewModel vm)
        {
            vm.PesquisarCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void DgdClientes_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ClienteConsultaViewModel vm)
        {
            if (vm.ConfirmarSelecaoCommand.CanExecute(null))
                vm.ConfirmarSelecaoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void DgdClientes_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (DataContext is ClienteConsultaViewModel vm && vm.ConfirmarSelecaoCommand.CanExecute(null))
            vm.ConfirmarSelecaoCommand.Execute(null);
    }
}
