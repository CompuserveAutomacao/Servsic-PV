using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ServSic.Core.Models;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class PedidoCadastroView : UserControl
{
    public Action? OnSolicitarHistorico { get; set; }
    private PedidoItem? _itemEmEdicao;
    private string _modalTipoDesconto = "P";

    public PedidoCadastroView()
    {
        InitializeComponent();
        DataContextChanged += PedidoCadastroView_DataContextChanged;
    }

    private void PedidoCadastroView_DataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is PedidoViewModel vm)
        {
            vm.OnSolicitarFocoSenhaGerente = FocarSenhaGerente;
        }
    }

    public void FocarSenhaGerente()
    {
        FocarComPrioridade(() =>
        {
            TxtSenhaGerente.Password = string.Empty;
            TxtSenhaGerente.Focus();
            Keyboard.Focus(TxtSenhaGerente);
        });
    }

    private void FocarComPrioridade(Action acao)
    {
        var priority = IsLoaded ? DispatcherPriority.Input : DispatcherPriority.Loaded;
        Dispatcher.BeginInvoke(priority, acao);
    }

    public void FocarCodigoProduto()
    {
        FocarComPrioridade(() =>
        {
            TxtCodigoProduto.Focus();
            Keyboard.Focus(TxtCodigoProduto);
            TxtCodigoProduto.SelectAll();
        });
    }

    public void FocarQuantidade()
    {
        FocarComPrioridade(() =>
        {
            TxtQuantidade.Focus();
            Keyboard.Focus(TxtQuantidade);
            TxtQuantidade.SelectAll();
        });
    }

    public void FocarVlUnitario()
    {
        FocarComPrioridade(() =>
        {
            TxtVlUnitario.Focus();
            Keyboard.Focus(TxtVlUnitario);
            TxtVlUnitario.SelectAll();
        });
    }

    public void FocarDescontoItem()
    {
        FocarComPrioridade(() =>
        {
            TxtDescontoItem.Focus();
            Keyboard.Focus(TxtDescontoItem);
            TxtDescontoItem.SelectAll();
        });
    }

    public void FocarBotaoAdicionar()
    {
        FocarComPrioridade(() =>
        {
            BtnAdicionarItem.Focus();
            Keyboard.Focus(BtnAdicionarItem);
        });
    }

    private void BtnHistorico_Click(object sender, RoutedEventArgs e) => OnSolicitarHistorico?.Invoke();

    private void TxtFiltroCliente_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm && vm.IsEdicaoPermitida)
        {
            vm.BuscarClienteRapidoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void TxtCodigoProduto_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm && vm.IsEdicaoPermitida)
        {
            vm.BuscarProdutoRapidoCommand.Execute(null);
            e.Handled = true;
        }
    }

    private void TxtQuantidade_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (DataContext is PedidoViewModel vm && vm.PermitirAlterarPrecoVenda)
                FocarVlUnitario();
            else
                FocarDescontoItem();
            e.Handled = true;
        }
    }

    private void TxtVlUnitario_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FocarDescontoItem();
            e.Handled = true;
        }
    }

    private void TxtDescontoItem_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            FocarBotaoAdicionar();
            e.Handled = true;
        }
    }

    // --- Edição de Quantidade do Item já Lançado ---
    private void BtnEditarQuantidadeItem_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PedidoViewModel vm || vm.IsEdicaoBloqueada) return;
        if (sender is not Button btn || btn.DataContext is not PedidoItem item) return;

        _itemEmEdicao = item;
        TxtModalQtdProdutoInfo.Text = $"{item.Produto}\nValor Unitário: {item.VlUnitario:C2}";
        TxtModalQtdItem.Text = item.Quantidade.ToString("0.##", CultureInfo.InvariantCulture);
        AtualizarPreviaSubtotalModal();
        ModalEditarQuantidadeItem.Visibility = Visibility.Visible;

        FocarComPrioridade(() =>
        {
            TxtModalQtdItem.Focus();
            Keyboard.Focus(TxtModalQtdItem);
            TxtModalQtdItem.SelectAll();
        });
    }

    private void AtualizarPreviaSubtotalModal()
    {
        if (_itemEmEdicao == null) return;
        if (decimal.TryParse(TxtModalQtdItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var qtd) && qtd > 0)
        {
            decimal prev = Math.Round(qtd * _itemEmEdicao.VlUnitario, 2);
            TxtModalQtdSubtotalPrevisto.Text = prev.ToString("C2");
        }
        else
        {
            TxtModalQtdSubtotalPrevisto.Text = "R$ 0,00";
        }
    }

    private void TxtModalQtdItem_TextChanged(object sender, TextChangedEventArgs e) => AtualizarPreviaSubtotalModal();

    private void BtnModalDiminuirQtd_Click(object sender, RoutedEventArgs e)
    {
        decimal.TryParse(TxtModalQtdItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var qtd);
        if (qtd > 1)
            TxtModalQtdItem.Text = (qtd - 1).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void BtnModalAumentarQtd_Click(object sender, RoutedEventArgs e)
    {
        decimal.TryParse(TxtModalQtdItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var qtd);
        TxtModalQtdItem.Text = (qtd + 1).ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void BtnFecharModalQtd_Click(object sender, RoutedEventArgs e)
    {
        ModalEditarQuantidadeItem.Visibility = Visibility.Collapsed;
        _itemEmEdicao = null;
        FocarCodigoProduto();
    }

    private void TxtModalQtdItem_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SalvarModalQuantidade();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            BtnFecharModalQtd_Click(sender, e);
            e.Handled = true;
        }
    }

    private void BtnSalvarModalQtd_Click(object sender, RoutedEventArgs e) => SalvarModalQuantidade();

    private void SalvarModalQuantidade()
    {
        if (_itemEmEdicao == null || DataContext is not PedidoViewModel vm) return;

        if (!decimal.TryParse(TxtModalQtdItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var novaQtd) || novaQtd <= 0)
        {
            vm.ExibirMensagem("Informe uma quantidade válida maior que zero.", false, 3000);
            return;
        }

        if (vm.AtualizarQuantidadeItem(_itemEmEdicao, novaQtd))
        {
            ModalEditarQuantidadeItem.Visibility = Visibility.Collapsed;
            _itemEmEdicao = null;
            FocarCodigoProduto();
        }
    }

    // --- Edição de Desconto do Item já Lançado ---
    private void BtnEditarDescontoItem_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not PedidoViewModel vm || vm.IsEdicaoBloqueada) return;
        if (sender is not Button btn || btn.DataContext is not PedidoItem item) return;

        _itemEmEdicao = item;
        _modalTipoDesconto = "P";
        BtnModalDescTipo.Content = "%";
        TxtModalDescProdutoInfo.Text = $"{item.Produto}\nSubtotal: {item.SubtotalBruto:C2} | Teto: {item.PerDescMaxFormatado} ({item.MaxDescontoValorFormatado})";
        TxtModalDescItem.Text = item.PercentualDesconto.ToString("N2", CultureInfo.InvariantCulture);
        ModalEditarDescontoItem.Visibility = Visibility.Visible;

        FocarComPrioridade(() =>
        {
            TxtModalDescItem.Focus();
            Keyboard.Focus(TxtModalDescItem);
            TxtModalDescItem.SelectAll();
        });
    }

    private void BtnModalDescTipo_Click(object sender, RoutedEventArgs e)
    {
        if (_itemEmEdicao == null) return;

        decimal.TryParse(TxtModalDescItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var valorAtual);

        if (_modalTipoDesconto == "P")
        {
            _modalTipoDesconto = "V";
            BtnModalDescTipo.Content = "R$";
            decimal valorReais = Math.Round((_itemEmEdicao.SubtotalBruto * valorAtual) / 100m, 2);
            TxtModalDescItem.Text = valorReais.ToString("N2", CultureInfo.InvariantCulture);
        }
        else
        {
            _modalTipoDesconto = "P";
            BtnModalDescTipo.Content = "%";
            decimal perc = _itemEmEdicao.SubtotalBruto > 0 ? Math.Round((valorAtual / _itemEmEdicao.SubtotalBruto) * 100m, 2) : 0m;
            TxtModalDescItem.Text = perc.ToString("N2", CultureInfo.InvariantCulture);
        }

        TxtModalDescItem.Focus();
        Keyboard.Focus(TxtModalDescItem);
        TxtModalDescItem.SelectAll();
    }

    private void BtnFecharModalDesc_Click(object sender, RoutedEventArgs e)
    {
        ModalEditarDescontoItem.Visibility = Visibility.Collapsed;
        _itemEmEdicao = null;
        FocarCodigoProduto();
    }

    private void TxtModalDescItem_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            SalvarModalDesconto();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            BtnFecharModalDesc_Click(sender, e);
            e.Handled = true;
        }
    }

    private void BtnSalvarModalDesc_Click(object sender, RoutedEventArgs e) => SalvarModalDesconto();

    private void SalvarModalDesconto()
    {
        if (_itemEmEdicao == null || DataContext is not PedidoViewModel vm) return;

        decimal.TryParse(TxtModalDescItem.Text.Trim().Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var valorInformado);

        decimal valorEmReais = _modalTipoDesconto == "P"
            ? Math.Round((_itemEmEdicao.SubtotalBruto * valorInformado) / 100m, 2)
            : valorInformado;

        if (vm.AtualizarDescontoItem(_itemEmEdicao, valorEmReais))
        {
            ModalEditarDescontoItem.Visibility = Visibility.Collapsed;
            _itemEmEdicao = null;
            FocarCodigoProduto();
        }
    }

    private void TxtSenhaGerente_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (DataContext is PedidoViewModel vm)
            vm.SenhaGerenteInput = TxtSenhaGerente.Password;
    }

    private void TxtSenhaGerente_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is PedidoViewModel vm && vm.ConfirmarLiberacaoGerenteCommand.CanExecute(null))
        {
            vm.ConfirmarLiberacaoGerenteCommand.Execute(null);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && DataContext is PedidoViewModel vmEsc)
        {
            vmEsc.CancelarLiberacaoGerenteCommand.Execute(null);
            FocarCodigoProduto();
            e.Handled = true;
        }
    }
}
