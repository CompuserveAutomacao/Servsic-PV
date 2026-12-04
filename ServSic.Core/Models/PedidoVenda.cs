using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace ServSic.Core.Models;

public class PedidoVenda
{
    public int Controle { get; set; }
    public int Pedido { get; set; }
    public DateTime Data { get; set; } = DateTime.Today;
    public string HoraIni { get; set; } = DateTime.Now.ToString("HH:mm");
    public int? LkCliente { get; set; }
    public string? Cliente { get; set; }
    public int? LkVendedor { get; set; }
    public string? Vendedor { get; set; }
    public string? VendedorCelular { get; set; }
    public string? VendedorTelefone { get; set; }

    public decimal Subtotal { get; set; } = 0m;
    public decimal Desconto { get; set; } = 0m;
    public decimal Acrescimo { get; set; } = 0m;
    public decimal Total { get; set; } = 0m;
    public decimal VlPago { get; set; } = 0m;
    public decimal Faturado { get; set; } = 0m;
    public int QtdItens { get; set; } = 0;

    /// <summary>
    /// Soma total de descontos (itens + desconto geral) para exibição em resumo/consulta.
    /// </summary>
    public decimal DescontoTotal => Math.Round((Itens?.Sum(i => i.Desconto) ?? 0m) + Desconto, 2);

    /// <summary>
    /// Soma total de acréscimos (itens + acréscimo geral) para exibição em resumo/consulta.
    /// </summary>
    public decimal AcrescimoGeral => Math.Round((Itens?.Sum(i => i.Acrescimo) ?? 0m) + Acrescimo, 2);

    /// <summary>
    /// Status: 'P' = Pré-Venda / Pedido de Venda (Padrão), 'O' = Orçamento, 'V' / 'F' = Venda Efetivada / Finalizada
    /// </summary>
    public string Status { get; set; } = "P";

    /// <summary>
    /// Venda: 0 = Pré-Venda / Orçamento, 1 = Venda Finalizada
    /// </summary>
    public int Venda { get; set; } = 0;
    public int Cancelada { get; set; } = 0;
    public int? LkUsuario { get; set; }
    public int LkCaixa { get; set; } = 1;
    public int IdEmpresa { get; set; } = 2;
    public int Bloqueado { get; set; } = 0;
    public decimal SaldoLimite { get; set; } = 0m;
    public int LkConvenio { get; set; } = 999;
    public decimal ComissaoNota { get; set; } = 0m;
    public decimal ComissaoItemValor { get; set; } = 0m;
    public int LkTipo { get; set; } = 0;
    public string? Codigo { get; set; }

    public string? Endereco { get; set; }
    public string? Numero { get; set; }
    public string? Bairro { get; set; }
    public string? Cidade { get; set; }
    public string? UF { get; set; }
    public string? CEP { get; set; }
    public string? CPF_CNPJ { get; set; }
    public string? Telefone { get; set; }
    public string? Email { get; set; }
    public string? ComplEnd { get; set; }
    public string? Obs { get; set; }
    public string? ClienteRefBan { get; set; }
    public string? ClienteObs { get; set; }

    public int? LkEnderecoCli { get; set; }
    public int? Entrega { get; set; }
    public DateTime? DataEntrega { get; set; }
    public int? LkEntregador { get; set; }
    public int? LkEntregaTx { get; set; }
    public decimal VlEntregaTx { get; set; } = 0m;

    public bool TemItensEntrega => Itens != null && System.Linq.Enumerable.Any(Itens, i => i.Entrega == 1);
    public bool TemEnderecoEntrega => !string.IsNullOrWhiteSpace(Endereco);

    public string EnderecoCompletoFormatado
    {
        get
        {
            var partes = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrWhiteSpace(Endereco))
            {
                string endNum = Endereco;
                if (!string.IsNullOrWhiteSpace(Numero)) endNum += $", {Numero}";
                partes.Add(endNum);
            }
            if (!string.IsNullOrWhiteSpace(ComplEnd)) partes.Add(ComplEnd);
            if (!string.IsNullOrWhiteSpace(Bairro)) partes.Add(Bairro);
            if (!string.IsNullOrWhiteSpace(Cidade))
            {
                string cidUf = Cidade;
                if (!string.IsNullOrWhiteSpace(UF)) cidUf += $" - {UF}";
                partes.Add(cidUf);
            }
            if (!string.IsNullOrWhiteSpace(CEP)) partes.Add($"CEP: {CEP}");
            return partes.Count > 0 ? string.Join(" - ", partes) : string.Empty;
        }
    }

    public ObservableCollection<PedidoItem> Itens { get; set; } = new();
    public List<FormaPagamento> Pagamentos { get; set; } = new();

    public decimal Entrada { get; set; } = 0m;
    public int? LkCxFecha { get; set; }
    public string? Nota { get; set; }

    public bool IsOrcamento => Status == "O";
    public bool IsVenda => Status == "V" || Venda == 1;

    /// <summary>
    /// Pré-vendas e orçamentos podem ser excluídos (mesmo com pagamentos).
    /// Vendas concluídas pelo caixa jamais podem ser excluídas.
    /// </summary>
    public bool PodeExcluir => !IsVenda;

    /// <summary>
    /// Indica se a venda/pedido já está concluída pelo caixa ou cancelada, tornando qualquer edição proibida no sistema.
    /// Pré-vendas ('P') e Orçamentos ('O') jamais são bloqueados para edição pelo operador.
    /// </summary>
    public bool IsConcluidaOuFechada => (Status == "V" || Venda == 1) || (Cancelada == 1 || Status == "C");

    /// <summary>
    /// Operação / Tipo do documento conforme regra do ERP Legado:
    /// 'O' = ORÇAMENTO, 'P' = PRÉ-VENDA, 'V' / Venda=1 = VENDA, 'C' / Cancelada=1 = CANCELADO
    /// </summary>
    public string OperacaoDescricao
    {
        get
        {
            if (Cancelada == 1 || Status == "C") return "CANCELADO";
            if (Status == "V" || Venda == 1) return "VENDA";
            if (Status == "P") return "PRÉ-VENDA";
            if (Status == "O") return "ORÇAMENTO";
            return "ORÇAMENTO";
        }
    }

    /// <summary>
    /// Situação operacional conforme regra do ERP CompuServe:
    /// - CONCLUIDA: Venda concretizada pelo caixa (Status 'V' ou Venda=1).
    /// - CANCELADA: Pedido/Orçamento cancelado.
    /// - FECHADA: Pré-Venda com formas de pagamento registradas (Entrada > 0, Faturado > 0 ou Pagamentos lançados).
    /// - FECHADO: Orçamento com formas de pagamento registradas (Entrada > 0, Faturado > 0 ou Pagamentos lançados).
    /// - PENDENTE: Orçamento ou Pré-Venda ativo aguardando faturamento/aprovação no caixa sem quitação.
    /// </summary>
    public string SituacaoDescricao
    {
        get
        {
            if (Cancelada == 1 || Status == "C") return "CANCELADA";
            if (Status == "V" || Venda == 1) return "CONCLUIDA";

            bool temPagamento = (Entrada > 0 || Faturado > 0 || (Pagamentos != null && Pagamentos.Count > 0)) && Total > 0;
            if (temPagamento)
            {
                return Status == "P" ? "FECHADA" : "FECHADO";
            }

            return "PENDENTE";
        }
    }

    public string StatusDescricao => OperacaoDescricao;

    public static bool IsDarkTheme { get; set; }

    // Cores de Badge para Operação
    public string OperacaoBgColor => OperacaoDescricao switch
    {
        "ORÇAMENTO" => IsDarkTheme ? "#0C4A6E" : "#E0F2FE",   // Azul
        "PRÉ-VENDA" => IsDarkTheme ? "#312E81" : "#EEF2FF",   // Índigo
        "VENDA"     => IsDarkTheme ? "#1E3A5F" : "#DBEAFE",   // Azul corporativo distinto
        "CANCELADO" => IsDarkTheme ? "#450A0A" : "#FEE2E2",   // Vermelho
        _ => IsDarkTheme ? "#1E293B" : "#F1F5F9"
    };

    public string OperacaoFgColor => OperacaoDescricao switch
    {
        "ORÇAMENTO" => IsDarkTheme ? "#38BDF8" : "#0284C7",
        "PRÉ-VENDA" => IsDarkTheme ? "#A5B4FC" : "#4F46E5",
        "VENDA"     => IsDarkTheme ? "#7DD3FC" : "#1D4ED8",
        "CANCELADO" => IsDarkTheme ? "#FCA5A5" : "#DC2626",
        _ => IsDarkTheme ? "#CBD5E1" : "#0B192C"
    };

    // Cores de Badge para Situação
    public string SituacaoBgColor => SituacaoDescricao switch
    {
        "PENDENTE"  => IsDarkTheme ? "#451A03" : "#FEF3C7",   // Âmbar
        "CONCLUIDA" => IsDarkTheme ? "#0F2942" : "#E0F2FE",   // Azul destaque
        "FECHADA"   => IsDarkTheme ? "#1E293B" : "#E2E8F0",   // Slate
        "FECHADO"   => IsDarkTheme ? "#1E293B" : "#E2E8F0",   // Slate
        "CANCELADA" => IsDarkTheme ? "#450A0A" : "#FEE2E2",   // Vermelho
        _ => IsDarkTheme ? "#1E293B" : "#F1F5F9"
    };

    public string SituacaoFgColor => SituacaoDescricao switch
    {
        "PENDENTE"  => IsDarkTheme ? "#FBBF24" : "#B45309",
        "CONCLUIDA" => IsDarkTheme ? "#38BDF8" : "#0369A1",
        "FECHADA"   => IsDarkTheme ? "#CBD5E1" : "#334155",
        "FECHADO"   => IsDarkTheme ? "#CBD5E1" : "#334155",
        "CANCELADA" => IsDarkTheme ? "#FCA5A5" : "#DC2626",
        _ => IsDarkTheme ? "#CBD5E1" : "#475569"
    };

    public string NumeroFormatado => Pedido > 0 ? $"Nº {Pedido}" : "Novo Pedido";
    public string DataFormatada => Data.ToString("dd/MM/yyyy");
    public string NotaFormatada => !string.IsNullOrWhiteSpace(Nota) ? $"NF: {Nota}" : "-";
    public string DocFormatado => !string.IsNullOrWhiteSpace(CPF_CNPJ) ? $"Doc: {CPF_CNPJ}" : "";
    public string TelFormatado => !string.IsNullOrWhiteSpace(Telefone) ? $"Tel: {Telefone}" : "";
    public string CidadeFormatada => !string.IsNullOrWhiteSpace(Cidade) ? $"Cidade: {Cidade}" : "";

    public bool HasEndereco => !string.IsNullOrWhiteSpace(Endereco) || !string.IsNullOrWhiteSpace(Bairro) || !string.IsNullOrWhiteSpace(Cidade);

    public string EnderecoFormatado
    {
        get
        {
            var partes = new System.Collections.Generic.List<string>();

            // Logradouro, Número e Complemento
            if (!string.IsNullOrWhiteSpace(Endereco))
            {
                string logradouro = Endereco.Trim();
                if (!string.IsNullOrWhiteSpace(Numero))
                    logradouro += $", {Numero.Trim()}";
                if (!string.IsNullOrWhiteSpace(ComplEnd) &&
                    !string.Equals(ComplEnd.Trim(), Endereco.Trim(), System.StringComparison.OrdinalIgnoreCase) &&
                    !Endereco.Trim().Contains(ComplEnd.Trim(), System.StringComparison.OrdinalIgnoreCase))
                {
                    logradouro += $" ({ComplEnd.Trim()})";
                }
                partes.Add(logradouro);
            }
            else if (!string.IsNullOrWhiteSpace(Numero))
            {
                string num = $"Nº {Numero.Trim()}";
                if (!string.IsNullOrWhiteSpace(ComplEnd))
                    num += $" ({ComplEnd.Trim()})";
                partes.Add(num);
            }
            else if (!string.IsNullOrWhiteSpace(ComplEnd))
            {
                partes.Add(ComplEnd.Trim());
            }

            // Bairro
            if (!string.IsNullOrWhiteSpace(Bairro))
                partes.Add($"Bairro: {Bairro.Trim()}");

            // Cidade / UF
            if (!string.IsNullOrWhiteSpace(Cidade))
            {
                string cidUf = Cidade.Trim();
                if (!string.IsNullOrWhiteSpace(UF))
                    cidUf += $" - {UF.Trim()}";
                partes.Add(cidUf);
            }
            else if (!string.IsNullOrWhiteSpace(UF))
            {
                partes.Add(UF.Trim());
            }

            // CEP
            if (!string.IsNullOrWhiteSpace(CEP))
                partes.Add($"CEP: {CEP.Trim()}");

            return partes.Count > 0 ? string.Join(" • ", partes) : "Endereço não cadastrado";
        }
    }

    public void RecalcularTotais()
    {
        foreach (var item in Itens)
        {
            item.RecalcularTotal();
        }

        Subtotal = Math.Round(Itens.Sum(i => i.SubtotalBruto), 2);
        decimal somaDescontosItens = Math.Round(Itens.Sum(i => i.Desconto), 2);
        decimal somaAcrescimosItens = Math.Round(Itens.Sum(i => i.Acrescimo), 2);

        // O total geral respeita os descontos dos itens e adicionais globais
        decimal totalFinal = Subtotal - (somaDescontosItens + Desconto) + (somaAcrescimosItens + Acrescimo);
        Total = totalFinal < 0 ? 0 : Math.Round(totalFinal, 2);
        QtdItens = Itens.Count;
    }
}
