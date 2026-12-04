using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using ServSic.Core.Models;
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
            _cadastroView.FocarQuantidade();
        };
        _produtoConsultaViewModel.OnVoltarAoPedido = () =>
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _produtoConsultaView = new ProdutoConsultaView { DataContext = _produtoConsultaViewModel };

        _pedidoViewModel.OnSolicitarConsultaProduto = filtro => MostrarConsultaProduto(filtro, !string.IsNullOrWhiteSpace(filtro));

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

    private void BtnNavBalcao_Click(object sender, RoutedEventArgs e) => MostrarCadastro();
    private void BtnNavConsulta_Click(object sender, RoutedEventArgs e) => MostrarConsulta();

    private void BtnConfigImpressora_Click(object sender, RoutedEventArgs e)
    {
        MostrarCadastro();
        _pedidoViewModel.ConfiguracaoImpressoraViewModel.AtualizarListaCommand.Execute(null);
        _pedidoViewModel.ConfiguracaoImpressoraViewModel.IsOpen = true;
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
        if (e.Key == Key.F2)
        {
            if (_pedidoViewModel.NovoCommand.CanExecute(null))
                _pedidoViewModel.NovoCommand.Execute(null);
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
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
