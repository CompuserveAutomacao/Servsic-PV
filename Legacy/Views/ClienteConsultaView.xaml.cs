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

    private void GarantirFocoQuandoCarregado(Action acao)
    {
        if (IsLoaded && IsVisible)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, acao);
        }
        else
        {
            void OnLoaded(object? s, RoutedEventArgs e)
            {
                Loaded -= OnLoaded;
                Dispatcher.BeginInvoke(DispatcherPriority.Input, acao);
            }
            Loaded += OnLoaded;
        }
    }

    private void FocarPesquisa()
    {
        TxtFiltro.Focus();
        Keyboard.Focus(TxtFiltro);
        TxtFiltro.SelectAll();
    }

    private void FocarLinhaSelecionada()
    {
        if (DgdClientes.Items.Count == 0) return;
        if (DgdClientes.SelectedIndex < 0) DgdClientes.SelectedIndex = 0;

        var item = DgdClientes.SelectedItem;
        DgdClientes.Focus();
        DgdClientes.ScrollIntoView(item);
        DgdClientes.UpdateLayout();

        if (DgdClientes.Columns.Count > 0)
            DgdClientes.CurrentCell = new DataGridCellInfo(item, DgdClientes.Columns[0]);

        if (DgdClientes.ItemContainerGenerator.ContainerFromIndex(DgdClientes.SelectedIndex) is DataGridRow row)
        {
            var cell = DgdClientes.Columns.Count > 0
                ? DgdClientes.Columns[0].GetCellContent(row)?.Parent as DataGridCell
                : null;

            if (cell != null)
            {
                cell.Focus();
                Keyboard.Focus(cell);
            }
            else
            {
                row.Focus();
                Keyboard.Focus(row);
            }
        }
        else
        {
            Keyboard.Focus(DgdClientes);
        }
    }

    public async void PrepararAbertura(string? filtroInicial = null)
    {
        if (DataContext is not ClienteConsultaViewModel vm) return;

        vm.Abrir(filtroInicial);
        await vm.PesquisarAsync();

        GarantirFocoQuandoCarregado(() =>
        {
            if (DgdClientes.Items.Count > 0)
            {
                DgdClientes.SelectedIndex = 0;
                FocarLinhaSelecionada();
            }
            else
            {
                FocarPesquisa();
            }
        });
    }

    private void TxtFiltro_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && DgdClientes.Items.Count > 0)
        {
            if (DgdClientes.SelectedIndex < 0) DgdClientes.SelectedIndex = 0;
            FocarLinhaSelecionada();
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
        if (e.Key == Key.Down && DgdClientes.Items.Count > 0)
        {
            DgdClientes.SelectedIndex = DgdClientes.SelectedIndex < 0
                ? 0
                : Math.Min(DgdClientes.SelectedIndex + 1, DgdClientes.Items.Count - 1);
            FocarLinhaSelecionada();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && DgdClientes.Items.Count > 0)
        {
            if (DgdClientes.SelectedIndex <= 0)
            {
                FocarPesquisa();
            }
            else
            {
                DgdClientes.SelectedIndex--;
                FocarLinhaSelecionada();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && DataContext is ClienteConsultaViewModel vm)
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
