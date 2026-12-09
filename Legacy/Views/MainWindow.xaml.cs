using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ServSic.Core.Models;
using ServSic.Core.Security;
using ServSic.Core.Services;
using ServsicPV.Legacy.ViewModels;

namespace ServsicPV.Legacy.Views;

public partial class MainWindow : Window
{
    private readonly Usuario _usuarioLogado;
    private readonly PedidoService _pedidoService;
    private readonly PedidoViewModel _pedidoViewModel;
    private readonly PedidoCadastroView _cadastroView;
    private readonly PedidoConsultaView _consultaView;
    private readonly PedidoConsultaViewModel _consultaViewModel;
    private readonly ClienteConsultaView _clienteConsultaView;
    private readonly ClienteConsultaViewModel _clienteConsultaViewModel;
    private readonly ProdutoConsultaView _produtoConsultaView;
    private readonly ProdutoConsultaViewModel _produtoConsultaViewModel;
    private readonly ParametrosVendaService _parametrosVendaService = new();

    public MainWindow(Usuario usuario)
    {
        InitializeComponent();

        _usuarioLogado = usuario;
        TxtUsuarioNome.Text = usuario.Nome;
        TxtUsuarioNivel.Text = $"{usuario.NivelDescricao} | Desc. Máx: {usuario.LimiteDescontoFormatado}";
        TxtVendedorNome.Text = !string.IsNullOrWhiteSpace(usuario.NomeVendedor)
            ? usuario.NomeVendedor
            : (usuario.LkVendedor.HasValue ? $"Vendedor #{usuario.LkVendedor}" : usuario.Nome);

        _pedidoService = new PedidoService();
        _pedidoViewModel = new PedidoViewModel(_pedidoService) { UsuarioLogado = usuario };
        _pedidoViewModel.OnTipoDocumentoAlterado = () =>
        {
            if (!ReferenceEquals(ContentArea.Content, _cadastroView))
                MostrarCadastro();
        };
        RootGrid.DataContext = _pedidoViewModel;

        _cadastroView = new PedidoCadastroView { DataContext = _pedidoViewModel };
        _cadastroView.OnSolicitarHistorico = MostrarConsulta;

        _consultaViewModel = new PedidoConsultaViewModel(_pedidoService) { UsuarioLogado = usuario };
        _consultaViewModel.OnEditarPedido = CarregarPedidoParaEdicao;
        _consultaView = new PedidoConsultaView { DataContext = _consultaViewModel };
        _consultaView.OnVoltarAoPedido = MostrarCadastro;

        _clienteConsultaViewModel = new ClienteConsultaViewModel(new ClienteService());
        _clienteConsultaViewModel.OnClienteSelecionado = cliente =>
        {
            _pedidoViewModel.SelecionarCliente(cliente);
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _clienteConsultaViewModel.OnVoltarAoPedido = () =>
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _clienteConsultaViewModel.OnSolicitarNovoCliente = () =>
        {
            MostrarCadastro();
            _pedidoViewModel.AbrirCadastroRapido();
        };
        _clienteConsultaView = new ClienteConsultaView { DataContext = _clienteConsultaViewModel };

        _pedidoViewModel.OnSolicitarConsultaCliente = filtro => MostrarConsultaCliente(filtro);

        _produtoConsultaViewModel = new ProdutoConsultaViewModel(new ProdutoService());
        _produtoConsultaViewModel.OnProdutoSelecionado = produto =>
        {
            _pedidoViewModel.SelecionarProdutoDaConsulta(produto);
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _produtoConsultaViewModel.OnVoltarAoPedido = () =>
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _produtoConsultaView = new ProdutoConsultaView { DataContext = _produtoConsultaViewModel };

        _pedidoViewModel.OnSolicitarConsultaProduto = filtro => MostrarConsultaProduto(filtro, !string.IsNullOrWhiteSpace(filtro));
        _pedidoViewModel.OnProdutoDefinido = () => _cadastroView.FocarQuantidade();
        _pedidoViewModel.OnItemAdicionado = () => _cadastroView.FocarCodigoProduto();
        _pedidoViewModel.OnItemAdicaoFalhou = () =>
        {
            if (_pedidoViewModel.ProdutoSelecionado == null)
                _cadastroView.FocarCodigoProduto();
            else
                _cadastroView.FocarQuantidade();
        };

        MostrarCadastro();

        Loaded += (_, _) => _cadastroView.FocarCodigoProduto();
    }

    private void MostrarCadastro() => ContentArea.Content = _cadastroView;

    private void MostrarConsulta()
    {
        ContentArea.Content = _consultaView;
        _ = _consultaViewModel.PesquisarAsync();
    }

    private void MostrarConsultaCliente(string? filtroInicial = null)
    {
        ContentArea.Content = _clienteConsultaView;
        _clienteConsultaView.PrepararAbertura(filtroInicial);
    }

    private void MostrarConsultaProduto(string? filtroInicial = null, bool pesquisar = false)
    {
        ContentArea.Content = _produtoConsultaView;
        _produtoConsultaView.PrepararAbertura(filtroInicial, pesquisar);
    }

    private async void CarregarPedidoParaEdicao(int controlePedido)
    {
        var pedido = await _pedidoService.ObterPorIdAsync(controlePedido);
        if (pedido != null)
        {
            await _pedidoViewModel.CarregarPedidoAsync(pedido);
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        }
    }

    private void BtnConfigImpressora_Click(object sender, RoutedEventArgs e)
    {
        MostrarCadastro();
        _pedidoViewModel.ConfiguracaoImpressoraViewModel.AtualizarListaCommand.Execute(null);
        _pedidoViewModel.ConfiguracaoImpressoraViewModel.IsOpen = true;
    }

    private void BtnConfigParametros_Click(object sender, RoutedEventArgs e)
    {
        TxtSenhaDiaConfig.Password = string.Empty;
        TxtErroSenhaDiaConfig.Text = string.Empty;
        TxtErroSenhaDiaConfig.Visibility = Visibility.Collapsed;
        ModalSenhaDiaConfig.Visibility = Visibility.Visible;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
        {
            TxtSenhaDiaConfig.Focus();
            Keyboard.Focus(TxtSenhaDiaConfig);
        }));
    }

    private void BtnCancelarSenhaDiaConfig_Click(object sender, RoutedEventArgs e)
    {
        ModalSenhaDiaConfig.Visibility = Visibility.Collapsed;
        _cadastroView.FocarCodigoProduto();
    }

    private void TxtSenhaDiaConfig_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ValidarSenhaDiaEConfigurar();
            e.Handled = true;
        }
    }

    private void BtnConfirmarSenhaDiaConfig_Click(object sender, RoutedEventArgs e) => ValidarSenhaDiaEConfigurar();

    private void ValidarSenhaDiaEConfigurar()
    {
        string senhaDigitada = TxtSenhaDiaConfig.Password?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(senhaDigitada) || senhaDigitada != ServPasswordHasher.GeraSenhaDia())
        {
            TxtErroSenhaDiaConfig.Text = "Senha do dia inválida.";
            TxtErroSenhaDiaConfig.Visibility = Visibility.Visible;
            TxtSenhaDiaConfig.SelectAll();
            TxtSenhaDiaConfig.Focus();
            return;
        }

        ModalSenhaDiaConfig.Visibility = Visibility.Collapsed;
        var config = _parametrosVendaService.ObterConfiguracao();
        ChkPermitirAlterarPreco.IsChecked = config.PermitirAlterarPrecoVenda;
        ChkPermitirFinalizarVenda.IsChecked = config.PermitirFinalizarVenda;
        ModalConfiguracoesSistema.Visibility = Visibility.Visible;
    }

    private void BtnCancelarConfigSistema_Click(object sender, RoutedEventArgs e)
    {
        ModalConfiguracoesSistema.Visibility = Visibility.Collapsed;
        _cadastroView.FocarCodigoProduto();
    }

    private void BtnSalvarConfigSistema_Click(object sender, RoutedEventArgs e)
    {
        var config = new ParametrosVendaConfig
        {
            PermitirAlterarPrecoVenda = ChkPermitirAlterarPreco.IsChecked == true,
            PermitirFinalizarVenda = ChkPermitirFinalizarVenda.IsChecked == true
        };
        _pedidoViewModel.AtualizarParametrosVenda(config);
        ModalConfiguracoesSistema.Visibility = Visibility.Collapsed;
        _pedidoViewModel.ExibirMensagem("Configurações salvas com sucesso.", true, 3000);
        _cadastroView.FocarCodigoProduto();
    }

    private void BtnSair_Click(object sender, RoutedEventArgs e)
    {
        var login = new LoginView();
        Application.Current.MainWindow = login;
        login.Show();
        Close();
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F7)
        {
            if (_pedidoViewModel.NovoCommand.CanExecute(null))
                _pedidoViewModel.NovoCommand.Execute(null);
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!FecharModaisAbertos())
            {
                MostrarConsulta();
            }
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F9)
        {
            if (_pedidoViewModel.IsEdicaoBloqueada) return;
            if (_pedidoViewModel.AlternarTipoCommand.CanExecute(null))
                _pedidoViewModel.AlternarTipoCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F3)
        {
            if (_pedidoViewModel.IsEdicaoBloqueada) return;
            MostrarConsultaCliente(string.Empty);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F4)
        {
            if (_pedidoViewModel.IsEdicaoBloqueada) return;
            MostrarConsultaProduto(string.Empty, true);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.F6)
        {
            if (_pedidoViewModel.IsEdicaoBloqueada) return;
            if (!ReferenceEquals(ContentArea.Content, _cadastroView))
                MostrarCadastro();

            if (_pedidoViewModel.AbrirCheckoutCommand.CanExecute(null))
                _pedidoViewModel.AbrirCheckoutCommand.Execute(null);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (FecharModaisAbertos())
            {
                _cadastroView.FocarCodigoProduto();
                e.Handled = true;
                return;
            }

            if (!ReferenceEquals(ContentArea.Content, _cadastroView))
            {
                MostrarCadastro();
                _cadastroView.FocarCodigoProduto();
                e.Handled = true;
            }
        }
    }

    private bool FecharModaisAbertos()
    {
        if (ModalSenhaDiaConfig.Visibility == Visibility.Visible)
        {
            ModalSenhaDiaConfig.Visibility = Visibility.Collapsed;
            return true;
        }
        if (ModalConfiguracoesSistema.Visibility == Visibility.Visible)
        {
            ModalConfiguracoesSistema.Visibility = Visibility.Collapsed;
            return true;
        }
        if (_pedidoViewModel.ConfiguracaoImpressoraViewModel.IsOpen)
        {
            _pedidoViewModel.ConfiguracaoImpressoraViewModel.IsOpen = false;
            return true;
        }
        if (_pedidoViewModel.CupomVisualizacaoViewModel.IsOpen)
        {
            _pedidoViewModel.CupomVisualizacaoViewModel.IsOpen = false;
            return true;
        }
        if (_pedidoViewModel.EnderecoEntregaViewModel.IsOpen)
        {
            _pedidoViewModel.EnderecoEntregaViewModel.IsOpen = false;
            return true;
        }
        if (_pedidoViewModel.IsCheckoutOpen)
        {
            _pedidoViewModel.FecharCheckout();
            return true;
        }
        if (_pedidoViewModel.IsCadastroRapidoClienteOpen)
        {
            _pedidoViewModel.IsCadastroRapidoClienteOpen = false;
            return true;
        }
        if (_pedidoViewModel.IsLiberacaoGerenteOpen)
        {
            _pedidoViewModel.CancelarLiberacaoGerente();
            return true;
        }
        if (_pedidoViewModel.IsObservacoesOpen)
        {
            _pedidoViewModel.IsObservacoesOpen = false;
            return true;
        }
        if (_pedidoViewModel.IsDecisaoOrcamentoOpen)
        {
            _pedidoViewModel.FecharDecisaoOrcamento();
            return true;
        }
        if (_pedidoViewModel.IsConfirmarAlteracaoTipoOpen)
        {
            _pedidoViewModel.CancelarAlteracaoTipo();
            return true;
        }
        if (_pedidoViewModel.IsConfirmarSalvarPendenteOpen)
        {
            _pedidoViewModel.CancelarSalvarPendente();
            return true;
        }
        return false;
    }
}
