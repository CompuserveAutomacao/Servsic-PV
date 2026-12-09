using System;
using System.Windows;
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
        if (DgdProdutos.Items.Count == 0) return;
        if (DgdProdutos.SelectedIndex < 0) DgdProdutos.SelectedIndex = 0;

        var item = DgdProdutos.SelectedItem;
        DgdProdutos.Focus();
        DgdProdutos.ScrollIntoView(item);
        DgdProdutos.UpdateLayout();

        if (DgdProdutos.Columns.Count > 0)
            DgdProdutos.CurrentCell = new DataGridCellInfo(item, DgdProdutos.Columns[0]);

        if (DgdProdutos.ItemContainerGenerator.ContainerFromIndex(DgdProdutos.SelectedIndex) is DataGridRow row)
        {
            var cell = DgdProdutos.Columns.Count > 0
                ? DgdProdutos.Columns[0].GetCellContent(row)?.Parent as DataGridCell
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
            Keyboard.Focus(DgdProdutos);
        }
    }

    public async void PrepararAbertura(string? filtroInicial = null, bool pesquisarImediato = true)
    {
        if (DataContext is not ProdutoConsultaViewModel vm) return;

        vm.FiltroTexto = filtroInicial ?? string.Empty;
        await vm.PesquisarImediatoAsync();

        GarantirFocoQuandoCarregado(() =>
        {
            if (DgdProdutos.Items.Count > 0 && DgdProdutos.SelectedIndex < 0)
                DgdProdutos.SelectedIndex = 0;

            FocarPesquisa();
        });
    }

    private void TxtFiltro_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down && DgdProdutos.Items.Count > 0)
        {
            if (DgdProdutos.SelectedIndex < 0) DgdProdutos.SelectedIndex = 0;
            FocarLinhaSelecionada();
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
        if (e.Key == Key.Down && DgdProdutos.Items.Count > 0)
        {
            DgdProdutos.SelectedIndex = DgdProdutos.SelectedIndex < 0
                ? 0
                : Math.Min(DgdProdutos.SelectedIndex + 1, DgdProdutos.Items.Count - 1);
            FocarLinhaSelecionada();
            e.Handled = true;
        }
        else if (e.Key == Key.Up && DgdProdutos.Items.Count > 0)
        {
            if (DgdProdutos.SelectedIndex <= 0)
            {
                FocarPesquisa();
            }
            else
            {
                DgdProdutos.SelectedIndex--;
                FocarLinhaSelecionada();
            }
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && DataContext is ProdutoConsultaViewModel vm)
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
