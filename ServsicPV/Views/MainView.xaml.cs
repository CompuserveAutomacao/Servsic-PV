using System;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using ServsicPV.Common;
using ServsicPV.ViewModels;
using ServSic.Core.Models;
using ServSic.Core.Services;

namespace ServsicPV.Views;

public partial class MainView : Window
{
    private readonly Usuario _usuarioLogado;
    private readonly PedidoCadastroView _cadastroView;
    private readonly PedidoViewModel _pedidoViewModel;
    private readonly PedidoConsultaView _consultaView;
    private readonly PedidoConsultaViewModel _consultaViewModel;
    private readonly ClienteConsultaView _clienteConsultaView;
    private readonly ClienteConsultaViewModel _clienteConsultaViewModel;
    private readonly ProdutoConsultaView _produtoConsultaView;
    private readonly ProdutoConsultaViewModel _produtoConsultaViewModel;
    private readonly LiberacoesView _liberacoesView;
    private readonly LiberacoesViewModel _liberacoesViewModel;
    private readonly LiberacaoService _liberacaoService;
    private readonly PedidoService _pedidoService;
    private readonly DesempenhoView _desempenhoView;
    private readonly DesempenhoViewModel _desempenhoViewModel;
    private readonly DesempenhoService _desempenhoService;

    public MainView(Usuario usuario)
    {
        this.InitializeComponent();

        _usuarioLogado = usuario;
        TxtUsuarioNome.Text = usuario.Nome;
        TxtUsuarioNivel.Text = $"{usuario.NivelDescricao} • Desc. Máx: {usuario.LimiteDescontoFormatado}";
        TxtVendedorNome.Text = !string.IsNullOrWhiteSpace(usuario.NomeVendedor)
            ? usuario.NomeVendedor
            : (usuario.LkVendedor.HasValue ? $"Vendedor #{usuario.LkVendedor}" : usuario.Nome);

        // Configura ícone e inicia a janela principal maximizada
        this.AppWindow.SetIcon("Assets/icoservsicpv.ico");
        this.AppWindow.Closing += AppWindow_Closing;

        if (this.AppWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }

        try
        {
            var hWnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            ShowWindow(hWnd, SW_MAXIMIZE);
        }
        catch { /* Fallback para presenter.Maximize */ }

        _ = Task.Run(async () => await ServSic.Core.Data.DatabaseMigrationService.ExecutarMigracaoAsync());
        _pedidoService = new PedidoService();
        _pedidoViewModel = new PedidoViewModel(_pedidoService);
        _pedidoViewModel.UsuarioLogado = usuario;
        _pedidoViewModel.OnTipoDocumentoAlterado = () =>
        {
            if (ReferenceEquals(ContentArea.Content, _consultaView) 
                || ReferenceEquals(ContentArea.Content, _clienteConsultaView)
                || ReferenceEquals(ContentArea.Content, _produtoConsultaView)
                || ReferenceEquals(ContentArea.Content, _desempenhoView))
            {
                MostrarCadastro();
            }
        };

        RootGrid.DataContext = _pedidoViewModel;
        ThemeManager.RegistrarRaiz(RootGrid);
        AtualizarIconeTema(ThemeManager.IsDarkMode);
        ThemeManager.ThemeChanged += OnThemeChanged;
        this.Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;

        // Verifica atualizações silenciosamente ao abrir a tela principal (forçando modal se houver nova versão)
        _ = _pedidoViewModel.AtualizacaoViewModel.VerificarSilenciosoAsync();

        _cadastroView = new PedidoCadastroView { DataContext = _pedidoViewModel };
        _cadastroView.OnSolicitarHistorico = () => MostrarConsulta();

        _consultaViewModel = new PedidoConsultaViewModel(_pedidoService) { UsuarioLogado = usuario };
        _consultaViewModel.OnEditarPedido = (controle) => CarregarPedidoParaEdicao(controle);
        _consultaView = new PedidoConsultaView { DataContext = _consultaViewModel };
        _consultaView.OnVoltarAoPedido = () => MostrarCadastro();

        // Tela Cheia Dedicada de Consulta de Clientes (F3)
        _clienteConsultaViewModel = new ClienteConsultaViewModel(new ClienteService());
        _clienteConsultaViewModel.OnClienteSelecionado = (cliente) =>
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

        _pedidoViewModel.OnSolicitarConsultaCliente = (filtro) =>
        {
            MostrarConsultaCliente(filtro);
        };

        // Tela Cheia Dedicada de Consulta de Produtos (F4 - ITENS)
        _produtoConsultaViewModel = new ProdutoConsultaViewModel(new ProdutoService());
        _produtoConsultaViewModel.OnProdutoSelecionado = (produto) =>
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

        _pedidoViewModel.OnSolicitarConsultaProduto = (filtro) =>
        {
            MostrarConsultaProduto(filtro, !string.IsNullOrWhiteSpace(filtro));
        };

        // Tela de Liberações de Supervisor / Gerente
        _liberacaoService = new LiberacaoService();
        _liberacoesViewModel = new LiberacoesViewModel(_liberacaoService) { UsuarioLogado = usuario };
        _liberacoesViewModel.OnVoltarAoPedido = () => MostrarCadastro();
        _liberacoesView = new LiberacoesView { DataContext = _liberacoesViewModel };

        if (usuario.Nivel >= 1)
        {
            BtnSupervisor.Visibility = Visibility.Visible;
            _liberacoesViewModel.PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(LiberacoesViewModel.ContadorPendentes))
                {
                    DispatcherQueue.TryEnqueue(() => AtualizarBadgeSupervisor(_liberacoesViewModel.ContadorPendentes));
                }
            };
            NotificationService.OnNotificacaoClicada = () =>
            {
                DispatcherQueue.TryEnqueue(() => MostrarLiberacoes());
            };
            _liberacoesViewModel.IniciarMonitoramento();
        }

        // Painel de Desempenho Individual (Últimos 7 dias)
        _desempenhoService = new DesempenhoService();
        _desempenhoViewModel = new DesempenhoViewModel(_desempenhoService) { UsuarioLogado = usuario };
        _desempenhoViewModel.OnVoltarAoBalcao = () =>
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        };
        _desempenhoView = new DesempenhoView { DataContext = _desempenhoViewModel };

        // Exibe tela de cadastro inicialmente
        MostrarCadastro();
    }

    private void MostrarCadastro()
    {
        ContentArea.Content = _cadastroView;
    }

    private void MostrarLiberacoes()
    {
        ContentArea.Content = _liberacoesView;
        _ = _liberacoesViewModel.CarregarDadosAsync(tocarSomSeHouverNovo: false);
        _liberacoesView.FocarGrade();
    }

    private void AtualizarBadgeSupervisor(int count)
    {
        if (count > 0)
        {
            BadgeContadorLiberacoes.Visibility = Visibility.Visible;
            TxtContadorLiberacoes.Text = count > 99 ? "99+" : count.ToString();
        }
        else
        {
            BadgeContadorLiberacoes.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnSupervisor_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(ContentArea.Content, _liberacoesView))
        {
            MostrarCadastro();
        }
        else
        {
            MostrarLiberacoes();
        }
    }

    private void MostrarDesempenho()
    {
        ContentArea.Content = _desempenhoView;
        _ = _desempenhoViewModel.CarregarDadosAsync();
    }

    private void BtnDesempenho_Click(object sender, RoutedEventArgs e)
    {
        if (ReferenceEquals(ContentArea.Content, _desempenhoView))
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
        }
        else
        {
            MostrarDesempenho();
        }
    }

    private void MostrarConsulta()
    {
        ContentArea.Content = _consultaView;
        _consultaViewModel.Abrir(_pedidoViewModel.UsuarioLogado);
        _consultaView.FocarGradeOuPesquisa();
    }

    private void MostrarConsultaCliente(string? filtro = null)
    {
        ContentArea.Content = _clienteConsultaView;
        _clienteConsultaViewModel.Abrir(filtro);
        _clienteConsultaView.FocarBarraPesquisa();
    }

    private void MostrarConsultaProduto(string? filtro = null, bool posicionarNoFim = false)
    {
        ContentArea.Content = _produtoConsultaView;
        _produtoConsultaViewModel.Abrir(filtro);
        _produtoConsultaView.FocarBarraPesquisa(posicionarNoFim || !string.IsNullOrWhiteSpace(filtro));
    }

    private async void CarregarPedidoParaEdicao(int controle)
    {
        if (_pedidoViewModel.TemDadosNaoSalvos)
        {
            MostrarCadastro();
            _pedidoViewModel.SolicitarCarregarPedido(controle, async (ctrl) => await ExecutarCarregarPedidoAsync(ctrl));
        }
        else
        {
            await ExecutarCarregarPedidoAsync(controle);
        }
    }

    private async Task ExecutarCarregarPedidoAsync(int controle)
    {
        try
        {
            var p = await _pedidoService.ObterPorIdAsync(controle);
            if (p != null)
            {
                await _pedidoViewModel.CarregarPedidoAsync(p);
                MostrarCadastro();
                _cadastroView.FocarCodigoProduto();
            }
        }
        catch (Exception ex)
        {
            _pedidoViewModel.ExibirMensagem($"Erro ao abrir pedido: {ex.Message}", false, 5000);
        }
    }

    private void OnF3GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ReferenceEquals(ContentArea.Content, _clienteConsultaView))
        {
            _clienteConsultaView.FocarBarraPesquisa();
            args.Handled = true;
            return;
        }

        MostrarConsultaCliente(_pedidoViewModel.FiltroCliente);
        args.Handled = true;
    }

    private void OnF4GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ReferenceEquals(ContentArea.Content, _produtoConsultaView))
        {
            _produtoConsultaView.FocarBarraPesquisa();
            args.Handled = true;
            return;
        }

        MostrarConsultaProduto(_pedidoViewModel.CodigoProdutoInput);
        args.Handled = true;
    }

    private void OnF5GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        MostrarCadastro();
        if (_pedidoViewModel.AbrirObservacoesCommand.CanExecute(null))
        {
            _pedidoViewModel.AbrirObservacoesCommand.Execute(null);
            args.Handled = true;
        }
    }

    private void OnF6GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (ReferenceEquals(ContentArea.Content, _cadastroView))
        {
            if (_pedidoViewModel.IsEdicaoBloqueada)
            {
                if (_pedidoViewModel.ReimprimirComprovanteCommand.CanExecute(null))
                {
                    _pedidoViewModel.ReimprimirComprovanteCommand.Execute(null);
                    args.Handled = true;
                }
            }
            else if (_pedidoViewModel.SalvarCommand.CanExecute(null))
            {
                _pedidoViewModel.SalvarCommand.Execute(null);
                args.Handled = true;
            }
        }
        else
        {
            MostrarCadastro();
            if (_pedidoViewModel.SalvarCommand.CanExecute(null))
            {
                _pedidoViewModel.SalvarCommand.Execute(null);
                args.Handled = true;
            }
        }
    }

    private void OnF7GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_pedidoViewModel.NovoCommand.CanExecute(null))
        {
            _pedidoViewModel.NovoCommand.Execute(null);
            args.Handled = true;
        }
    }

    private void OnF9GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_pedidoViewModel.AlternarTipoCommand.CanExecute(null))
        {
            _pedidoViewModel.AlternarTipoCommand.Execute(null);
            args.Handled = true;
        }
    }

    private void OnF8GlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        MostrarConsulta();
        args.Handled = true;
    }

    private void OnCtrlFGlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        MostrarConsulta();
        args.Handled = true;
    }

    private void OnCtrlEGlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        MostrarCadastro();
        _ = _pedidoViewModel.AbrirEnderecoEntregaAsync();
        args.Handled = true;
    }

    private void OnEscapeGlobalInvoked(Microsoft.UI.Xaml.Input.KeyboardAccelerator sender, Microsoft.UI.Xaml.Input.KeyboardAcceleratorInvokedEventArgs args)
    {
        if (_pedidoViewModel.EnderecoEntregaViewModel.IsOpen)
        {
            _pedidoViewModel.EnderecoEntregaViewModel.Fechar();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsLiberacaoGerenteOpen)
        {
            _pedidoViewModel.CancelarLiberacaoGerente();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsConfirmarSalvarPendenteOpen)
        {
            _pedidoViewModel.CancelarSalvarPendente();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.AtualizacaoViewModel.IsOpen && _pedidoViewModel.AtualizacaoViewModel.CanClose)
        {
            _pedidoViewModel.AtualizacaoViewModel.Fechar();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.ConfiguracaoImpressoraViewModel.IsOpen)
        {
            _pedidoViewModel.ConfiguracaoImpressoraViewModel.Fechar();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.CupomVisualizacaoViewModel.IsOpen)
        {
            _pedidoViewModel.CupomVisualizacaoViewModel.Fechar();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsObservacoesOpen)
        {
            _pedidoViewModel.IsObservacoesOpen = false;
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsCheckoutOpen)
        {
            _pedidoViewModel.FecharCheckout();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsConfirmarAlteracaoTipoOpen)
        {
            _pedidoViewModel.CancelarAlteracaoTipo();
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsCadastroRapidoClienteOpen)
        {
            _pedidoViewModel.IsCadastroRapidoClienteOpen = false;
            args.Handled = true;
            return;
        }

        if (_pedidoViewModel.IsConsultaClienteOpen)
        {
            _pedidoViewModel.IsConsultaClienteOpen = false;
            args.Handled = true;
            return;
        }

        if (ReferenceEquals(ContentArea.Content, _consultaView)
            || ReferenceEquals(ContentArea.Content, _clienteConsultaView)
            || ReferenceEquals(ContentArea.Content, _produtoConsultaView)
            || ReferenceEquals(ContentArea.Content, _desempenhoView))
        {
            MostrarCadastro();
            _cadastroView.FocarCodigoProduto();
            args.Handled = true;
            return;
        }
    }

    private void OnThemeChanged(bool isDark) => AtualizarIconeTema(isDark);

    private void AtualizarIconeTema(bool isDark)
    {
        IconTema.Symbol = isDark ? FluentIcons.Common.Symbol.WeatherSunny : FluentIcons.Common.Symbol.WeatherMoon;
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(BtnTema, isDark ? "Alternar para Modo Claro" : "Alternar para Modo Escuro");
    }

    private async void BtnTema_Click(object sender, RoutedEventArgs e)
    {
        ThemeManager.AlternarTema();

        if (ReferenceEquals(ContentArea.Content, _consultaView))
        {
            await _consultaViewModel.PesquisarAsync();
        }
        else if (ReferenceEquals(ContentArea.Content, _produtoConsultaView))
        {
            await _produtoConsultaViewModel.PesquisarAsync();
        }
    }

    private async void BtnAtualizacoes_Click(object sender, RoutedEventArgs e)
    {
        await _pedidoViewModel.AtualizacaoViewModel.VerificarComFeedbackAsync((msg, sucesso) =>
        {
            _pedidoViewModel.ExibirMensagem(msg, sucesso);
        });
    }

    private void BtnConfiguracoes_Click(object sender, RoutedEventArgs e)
    {
        _pedidoViewModel.ConfiguracaoImpressoraViewModel.Abrir();
    }

    private void BtnSair_Click(object sender, RoutedEventArgs e)
    {
        if (_pedidoViewModel.TemDadosNaoSalvos)
        {
            MostrarCadastro();
            _pedidoViewModel.SolicitarSair(() =>
            {
                var login = new LoginView();
                login.Activate();
                this.Close();
            });
            return;
        }

        _liberacoesViewModel.PararMonitoramento();
        var loginView = new LoginView();
        loginView.Activate();
        this.Close();
    }

    private void AppWindow_Closing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        if (_pedidoViewModel.TemDadosNaoSalvos)
        {
            args.Cancel = true;
            MostrarCadastro();
            _pedidoViewModel.SolicitarSair(() =>
            {
                this.AppWindow.Closing -= AppWindow_Closing;
                this.Close();
            });
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
    private const int SW_MAXIMIZE = 3;
}
