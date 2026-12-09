using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using System.Windows.Input;
using ServsicPV.Legacy.Common;
using ServSic.Core.Models;
using ServSic.Core.Services;

namespace ServsicPV.Legacy.ViewModels;

public class PedidoConsultaViewModel : ViewModelBase
{
    private readonly PedidoService _pedidoService;
    private string _filtroTexto = string.Empty;
    private string _filtroStatus = "TODOS";
    private DateTimeOffset? _dataInicio = DateTimeOffset.Now.AddDays(-7);
    private DateTimeOffset? _dataFim = DateTimeOffset.Now;
    private bool _isBusy;
    private string _mensagem = string.Empty;
    private PedidoVenda? _pedidoSelecionado;

    public Usuario? UsuarioLogado { get; set; }

    public ObservableCollection<PedidoVenda> Pedidos { get; } = new();

    public string FiltroTexto
    {
        get => _filtroTexto;
        set => SetProperty(ref _filtroTexto, value);
    }

    public string FiltroStatus
    {
        get => _filtroStatus;
        set
        {
            if (SetProperty(ref _filtroStatus, value))
            {
                _ = PesquisarAsync();
            }
        }
    }

    public DateTimeOffset? DataInicio
    {
        get => _dataInicio;
        set
        {
            if (SetProperty(ref _dataInicio, value))
                OnPropertyChanged(nameof(DataInicioDate));
        }
    }

    public DateTimeOffset? DataFim
    {
        get => _dataFim;
        set
        {
            if (SetProperty(ref _dataFim, value))
                OnPropertyChanged(nameof(DataFimDate));
        }
    }

    public DateTime? DataInicioDate
    {
        get => _dataInicio?.DateTime;
        set
        {
            DateTimeOffset? novo = value.HasValue ? new DateTimeOffset(value.Value) : null;
            if (DataInicio != novo)
            {
                DataInicio = novo;
                _ = PesquisarAsync();
            }
        }
    }

    public DateTime? DataFimDate
    {
        get => _dataFim?.DateTime;
        set
        {
            DateTimeOffset? novo = value.HasValue ? new DateTimeOffset(value.Value) : null;
            if (DataFim != novo)
            {
                DataFim = novo;
                _ = PesquisarAsync();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        set => SetProperty(ref _isBusy, value);
    }

    private System.Threading.CancellationTokenSource? _mensagemCts;
    private System.Windows.Threading.Dispatcher? _dispatcher;

    public string Mensagem
    {
        get => _mensagem;
        set
        {
            if (SetProperty(ref _mensagem, value))
            {
                _mensagemCts?.Cancel();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    _dispatcher ??= System.Windows.Application.Current?.Dispatcher ?? System.Windows.Threading.Dispatcher.CurrentDispatcher;
                    _mensagemCts = new System.Threading.CancellationTokenSource();
                    var token = _mensagemCts.Token;
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            await Task.Delay(4000, token);
                            if (!token.IsCancellationRequested)
                            {
                                void Limpar()
                                {
                                    if (!token.IsCancellationRequested && _mensagem == value)
                                    {
                                        Mensagem = string.Empty;
                                    }
                                }

                                if (_dispatcher != null)
                                    _dispatcher.BeginInvoke((Action)Limpar);
                                else
                                    Limpar();
                            }
                        }
                        catch { }
                    }, token);
                }
            }
        }
    }

    private PedidoVenda? _pedidoDetalhe;
    private bool _isCarregandoDetalhes;

    public PedidoVenda? PedidoDetalhe
    {
        get => _pedidoDetalhe;
        set
        {
            if (SetProperty(ref _pedidoDetalhe, value))
            {
                OnPropertyChanged(nameof(HasPedidoDetalhe));
                OnPropertyChanged(nameof(HasPagamentos));
                OnPropertyChanged(nameof(HasItensDetalhe));
            }
        }
    }

    public bool HasPedidoDetalhe => PedidoDetalhe != null;
    public bool HasPagamentos => PedidoDetalhe?.Pagamentos?.Count > 0;
    public bool HasItensDetalhe => PedidoDetalhe?.Itens?.Count > 0;

    private string _abaDetalhes = "PRODUTOS";
    public string AbaDetalhes
    {
        get => _abaDetalhes;
        set
        {
            if (SetProperty(ref _abaDetalhes, value))
            {
                OnPropertyChanged(nameof(IsAbaProdutos));
                OnPropertyChanged(nameof(IsAbaPagamentos));
            }
        }
    }

    public bool IsAbaProdutos => AbaDetalhes == "PRODUTOS";
    public bool IsAbaPagamentos => AbaDetalhes == "PAGAMENTOS";

    public bool IsCarregandoDetalhes
    {
        get => _isCarregandoDetalhes;
        set => SetProperty(ref _isCarregandoDetalhes, value);
    }

    public PedidoVenda? PedidoSelecionado
    {
        get => _pedidoSelecionado;
        set
        {
            if (SetProperty(ref _pedidoSelecionado, value))
            {
                _ = CarregarDetalhesAsync(value);
            }
        }
    }

    public async Task CarregarDetalhesAsync(PedidoVenda? pedido)
    {
        if (pedido == null)
        {
            PedidoDetalhe = null;
            return;
        }

        try
        {
            IsCarregandoDetalhes = true;
            var completo = await _pedidoService.ObterPorIdAsync(pedido.Controle);
            PedidoDetalhe = completo ?? pedido;
        }
        catch
        {
            PedidoDetalhe = pedido;
        }
        finally
        {
            IsCarregandoDetalhes = false;
        }
    }

    private bool _isConfirmacaoExclusaoOpen;
    private string _tituloConfirmacaoExclusao = string.Empty;
    private string _mensagemConfirmacaoExclusao = string.Empty;
    private PedidoVenda? _pedidoParaExcluir;

    public bool IsConfirmacaoExclusaoOpen
    {
        get => _isConfirmacaoExclusaoOpen;
        set => SetProperty(ref _isConfirmacaoExclusaoOpen, value);
    }

    public string TituloConfirmacaoExclusao
    {
        get => _tituloConfirmacaoExclusao;
        set => SetProperty(ref _tituloConfirmacaoExclusao, value);
    }

    public string MensagemConfirmacaoExclusao
    {
        get => _mensagemConfirmacaoExclusao;
        set => SetProperty(ref _mensagemConfirmacaoExclusao, value);
    }

    public Action<int>? OnEditarPedido { get; set; }
    public Func<string, Task<string?>>? OnEscolherCaminhoSalvarPdf { get; set; }

    public ICommand PesquisarCommand { get; }
    public ICommand EditarCommand { get; }
    public ICommand ConverterVendaCommand { get; }
    public ICommand SelecionarAbaCommand { get; }
    public ICommand SolicitarExcluirCommand { get; }
    public ICommand ConfirmarExclusaoCommand { get; }
    public ICommand CancelarExclusaoCommand { get; }
    public ICommand ImprimirCommand { get; }
    public ICommand SalvarPdfCommand { get; }
    public ICommand FecharMensagemCommand { get; }

    public PedidoConsultaViewModel(PedidoService? pedidoService = null)
    {
        _pedidoService = pedidoService ?? new PedidoService();

        PesquisarCommand = new RelayCommand(async _ => await PesquisarAsync());
        EditarCommand = new RelayCommand<PedidoVenda>(p => Editar(p));
        ConverterVendaCommand = new RelayCommand<PedidoVenda>(async p => await ConverterVendaAsync(p));
        SelecionarAbaCommand = new RelayCommand<string>(aba => { if (!string.IsNullOrEmpty(aba)) AbaDetalhes = aba; });

        SolicitarExcluirCommand = new RelayCommand<PedidoVenda>(p => SolicitarExcluir(p));
        ConfirmarExclusaoCommand = new RelayCommand(async _ => await ExecutarExclusaoConfirmadaAsync());
        CancelarExclusaoCommand = new RelayCommand(_ =>
        {
            _pedidoParaExcluir = null;
            IsConfirmacaoExclusaoOpen = false;
        });
        ImprimirCommand = new RelayCommand(async _ => await ImprimirPedidoSelecionadoAsync());
        SalvarPdfCommand = new RelayCommand(async _ => await SalvarPdfSelecionadoAsync());
        FecharMensagemCommand = new RelayCommand(_ => Mensagem = string.Empty);

        _ = PesquisarAsync();
    }

    public void SolicitarExcluir(PedidoVenda? item = null)
    {
        item ??= PedidoSelecionado ?? PedidoDetalhe;
        if (item == null)
        {
            Mensagem = "Nenhum pedido ou orçamento selecionado para exclusão.";
            return;
        }

        // Vendas concluídas pelo caixa jamais podem ser excluídas
        if (item.IsVenda || item.Status == "V" || item.Venda == 1)
        {
            Mensagem = $"O Pedido Nº {item.Pedido} é uma venda concluída e faturada. Vendas não podem ser excluídas.";
            return;
        }

        _pedidoParaExcluir = item;
        TituloConfirmacaoExclusao = item.IsOrcamento ? "Excluir Orçamento" : "Excluir Pré-Venda";
        MensagemConfirmacaoExclusao = $"Deseja realmente excluir em definitivo o {item.OperacaoDescricao} Nº {item.Pedido} do cliente '{item.Cliente}'?\n\nEsta ação apagará permanentemente o documento, itens e pagamentos das tabelas do banco de dados.";
        IsConfirmacaoExclusaoOpen = true;
    }

    private async Task ExecutarExclusaoConfirmadaAsync()
    {
        IsConfirmacaoExclusaoOpen = false;
        var item = _pedidoParaExcluir;
        _pedidoParaExcluir = null;

        if (item == null) return;

        // Trava final de segurança: Vendas jamais podem ser excluídas
        if (item.IsVenda || item.Status == "V" || item.Venda == 1)
        {
            Mensagem = "Vendas concluídas não podem ser excluídas.";
            return;
        }

        try
        {
            IsBusy = true;
            await _pedidoService.ExcluirPedidoCompletoAsync(item.Controle, item.Pedido);

            if (PedidoSelecionado?.Controle == item.Controle)
            {
                PedidoSelecionado = null;
            }
            if (PedidoDetalhe?.Controle == item.Controle)
            {
                PedidoDetalhe = null;
            }

            Mensagem = $"{item.OperacaoDescricao} Nº {item.Pedido} excluído com sucesso das tabelas do banco de dados.";
            await PesquisarAsync();
        }
        catch (Exception ex)
        {
            Mensagem = $"Erro ao excluir: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task ImprimirPedidoSelecionadoAsync()
    {
        var item = PedidoSelecionado ?? PedidoDetalhe;
        if (item == null)
        {
            Mensagem = "Selecione um pedido ou orçamento para imprimir.";
            return;
        }

        try
        {
            IsBusy = true;
            var completo = await _pedidoService.ObterPorIdAsync(item.Controle) ?? item;
            var configService = new ImpressoraConfigService();
            var config = configService.ObterConfiguracao();

            if (string.IsNullOrWhiteSpace(config.NomeImpressora))
            {
                Mensagem = "Nenhuma impressora configurada no sistema. Acesse as configurações no topo para definir a impressora.";
                return;
            }

            var empresa = await configService.ObterDadosEmpresaAsync();
            var formatador = new CupomFormatadorService();
            string textoCupom = formatador.GerarTextoCupom(completo, empresa, config);

            var termica = new ImpressaoTermicaService();
            int vias = config.DuasVias ? 2 : 1;
            for (int i = 0; i < vias; i++)
            {
                termica.ImprimirTexto(config.NomeImpressora, textoCupom, config.CortarPapel, config.ImprimirNegrito);
            }

            // Conclui impressão silenciosamente sem poluir a interface com banner de status
            Mensagem = string.Empty;
        }
        catch (Exception ex)
        {
            Mensagem = $"Erro ao imprimir comprovante: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task SalvarPdfSelecionadoAsync()
    {
        var item = PedidoSelecionado ?? PedidoDetalhe;
        if (item == null)
        {
            Mensagem = "Selecione um pedido ou orçamento para gerar o PDF.";
            return;
        }

        try
        {
            IsBusy = true;
            Mensagem = "Abrindo documento PDF no leitor padrão...";

            var completo = await _pedidoService.ObterPorIdAsync(item.Controle) ?? item;
            var configService = new ImpressoraConfigService();
            var empresa = await configService.ObterDadosEmpresaAsync();

            string tipoDoc = completo.IsOrcamento ? "Orcamento" : "Pedido";
            string nomeArquivoSugerido = $"{tipoDoc}_{completo.Pedido}.pdf";

            // Gera diretamente no diretório temporário para abertura instantânea no leitor padrão (navegador ou leitor de PDF)
            string caminhoFinal = System.IO.Path.Combine(System.IO.Path.GetTempPath(), nomeArquivoSugerido);

            var pdfService = new PedidoPdfService();
            await pdfService.SalvarPdfArquivoAsync(completo, empresa, caminhoFinal);

            Mensagem = $"Documento PDF aberto com sucesso: {nomeArquivoSugerido}";

            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = caminhoFinal,
                    UseShellExecute = true
                });
            }
            catch (Exception exProc)
            {
                Mensagem = $"PDF gerado em {caminhoFinal}, mas não foi possível abrir o leitor padrão: {exProc.Message}";
            }
        }
        catch (Exception ex)
        {
            Mensagem = $"Erro ao gerar PDF: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public void Abrir(Usuario? usuario = null)
    {
        if (usuario != null) UsuarioLogado = usuario;
        DataInicio = DateTimeOffset.Now.AddDays(-7);
        DataFim = DateTimeOffset.Now;
        _ = PesquisarAsync();
    }

    public void AbrirVendaSelecionada()
    {
        var item = PedidoSelecionado ?? PedidoDetalhe;
        if (item != null)
        {
            Editar(item);
        }
    }

    public async Task PesquisarAsync()
    {
        try
        {
            IsBusy = true;
            Mensagem = string.Empty;
            Pedidos.Clear();

            string? statusParam = FiltroStatus?.Trim().ToUpperInvariant() switch
            {
                "ORÇAMENTOS" or "ORCAMENTOS" => "O",
                "PRÉ-VENDAS" or "PRE-VENDAS" or "PRÉ-VENDA" or "PRE-VENDA" => "P",
                "VENDAS" or "VENDA" => "V",
                "CANCELADOS" or "CANCELADO" => "C",
                _ => null
            };

            int? lkUsuario = UsuarioLogado?.Controle;
            int? lkVendedor = UsuarioLogado?.LkVendedor;

            var lista = await _pedidoService.ListarAsync(
                statusParam,
                FiltroTexto,
                DataInicio?.DateTime,
                DataFim?.DateTime,
                250,
                lkUsuario,
                lkVendedor
            );

            foreach (var p in lista)
            {
                Pedidos.Add(p);
            }

            if (Pedidos.Count > 0)
            {
                PedidoSelecionado = Pedidos[0];
            }
            else
            {
                PedidoSelecionado = null;
                PedidoDetalhe = null;
                Mensagem = "Nenhum pedido ou orçamento encontrado com os filtros aplicados.";
            }
        }
        catch (Exception ex)
        {
            Mensagem = $"Erro ao pesquisar pedidos: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Editar(PedidoVenda? p)
    {
        var item = p ?? PedidoSelecionado;
        if (item != null)
        {
            OnEditarPedido?.Invoke(item.Controle);
        }
    }

    private async Task ConverterVendaAsync(PedidoVenda? p)
    {
        var item = p ?? PedidoSelecionado;
        if (item == null || item.Status != "O") return;

        try
        {
            IsBusy = true;
            bool ok = await _pedidoService.ConverterOrcamentoEmVendaAsync(item.Controle);
            if (ok)
            {
                item.Status = "P";
                item.Venda = 0;
                Mensagem = $"Orçamento #{item.Pedido} convertido para Pré-Venda com sucesso!";
                await PesquisarAsync();
            }
        }
        catch (Exception ex)
        {
            Mensagem = $"Erro ao converter: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
