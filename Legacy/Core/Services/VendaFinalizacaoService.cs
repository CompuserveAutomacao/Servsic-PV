using System;
using System.Data;
using System.Data.SqlClient;
using System.Threading.Tasks;
using Dapper;
using ServSic.Core.Data;

namespace ServSic.Core.Services;

public class VendaFinalizacaoResult
{
    public bool Sucesso { get; set; }
    public string CodigoResultado { get; set; } = string.Empty;
    public string Mensagem { get; set; } = string.Empty;
    public bool JaFinalizada { get; set; }
    public int QtdItensBaixados { get; set; }
    public int QtdTitulosCr1 { get; set; }
    public int QtdTitulosCr6 { get; set; }
    public int QtdLancCaixa { get; set; }
    public string FechamentoToken { get; set; } = string.Empty;
}

/// <summary>
/// Serviço responsável por finalizar vendas de forma transacional e idempotente
/// através da stored procedure dbo.sp_Venda_Finalizar.
/// </summary>
public class VendaFinalizacaoService
{
    public async Task<VendaFinalizacaoResult> FinalizarVendaAsync(
        int pedido,
        int? idEmpresa,
        int lkUsuario,
        int? lkCaixa = 1,
        string terminal = "LEGACY:PDV",
        bool converterPreVenda = false,
        bool converterOrcamento = false,
        string? idempotencyKey = null)
    {
        string token = string.IsNullOrWhiteSpace(idempotencyKey)
            ? Guid.NewGuid().ToString()
            : idempotencyKey.Trim();

        try
        {
            using var conn = DbConnectionFactory.CreateConnection();
            var parameters = new DynamicParameters();
            parameters.Add("@Pedido", pedido, DbType.Int32);
            parameters.Add("@IdEmpresa", idEmpresa, DbType.Int32);
            parameters.Add("@LkUsuario", lkUsuario, DbType.Int32);
            parameters.Add("@LkCaixa", lkCaixa ?? 1, DbType.Int32);
            parameters.Add("@Terminal", terminal, DbType.String, size: 30);
            parameters.Add("@ConverterPreVenda", converterPreVenda, DbType.Boolean);
            parameters.Add("@ConverterOrcamento", converterOrcamento, DbType.Boolean);
            parameters.Add("@IdempotencyKey", token, DbType.String, size: 36);
            parameters.Add("@CodigoResultado", dbType: DbType.String, size: 30, direction: ParameterDirection.Output);
            parameters.Add("@Mensagem", dbType: DbType.String, size: 250, direction: ParameterDirection.Output);

            var row = await conn.QueryFirstOrDefaultAsync<dynamic>(
                "dbo.sp_Venda_Finalizar",
                parameters,
                commandType: CommandType.StoredProcedure);

            string codigo = parameters.Get<string>("@CodigoResultado") ?? string.Empty;
            string mensagem = parameters.Get<string>("@Mensagem") ?? string.Empty;

            if (string.IsNullOrWhiteSpace(codigo) && row != null)
            {
                codigo = Convert.ToString(row.CodigoResultado ?? string.Empty);
                mensagem = Convert.ToString(row.Mensagem ?? string.Empty);
            }

            bool sucesso = string.Equals(codigo, "OK_FINALIZADA", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(codigo, "OK_JA_FINALIZADA", StringComparison.OrdinalIgnoreCase);

            var result = new VendaFinalizacaoResult
            {
                Sucesso = sucesso,
                CodigoResultado = codigo,
                Mensagem = string.IsNullOrWhiteSpace(mensagem)
                    ? (sucesso ? "Venda finalizada com sucesso." : "Não foi possível finalizar a venda.")
                    : mensagem,
                JaFinalizada = string.Equals(codigo, "OK_JA_FINALIZADA", StringComparison.OrdinalIgnoreCase),
                FechamentoToken = token
            };

            if (row != null)
            {
                try
                {
                    if (row.QtdItensBaixados != null) result.QtdItensBaixados = Convert.ToInt32(row.QtdItensBaixados);
                    if (row.QtdTitulosCr1 != null) result.QtdTitulosCr1 = Convert.ToInt32(row.QtdTitulosCr1);
                    if (row.QtdTitulosCr6 != null) result.QtdTitulosCr6 = Convert.ToInt32(row.QtdTitulosCr6);
                    if (row.QtdLancCaixa != null) result.QtdLancCaixa = Convert.ToInt32(row.QtdLancCaixa);
                }
                catch
                {
                    // Colunas opcionais dependendo do retorno (ex: OK_JA_FINALIZADA)
                }
            }

            return result;
        }
        catch (SqlException sqlEx) when (sqlEx.Number == 2812)
        {
            return new VendaFinalizacaoResult
            {
                Sucesso = false,
                CodigoResultado = "SP_NAO_ENCONTRADA",
                Mensagem = "A procedure dbo.sp_Venda_Finalizar não está instalada neste banco de dados. Execute os scripts da pasta StoreProcedureFechamentoVenda."
            };
        }
        catch (Exception ex)
        {
            return new VendaFinalizacaoResult
            {
                Sucesso = false,
                CodigoResultado = "ERR_EXCECAO",
                Mensagem = $"Erro ao executar finalização da venda: {ex.Message}"
            };
        }
    }
}
