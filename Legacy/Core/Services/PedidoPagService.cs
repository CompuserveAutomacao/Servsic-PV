using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using ServSic.Core.Data;
using ServSic.Core.Models;

namespace ServSic.Core.Services;

/// <summary>
/// Serviço responsável exclusivamente pelas formas de pagamento / parcelas do pedido (TabEst3C).
/// Alimenta a tabela de quitação e contas a receber exatamente como o ERP da CompuServe.
/// </summary>
public class PedidoPagService
{
    public async Task<IReadOnlyList<FormaPagamento>> ObterPagamentosPorPedidoAsync(int pedidoNum)
    {
        using var conn = DbConnectionFactory.CreateConnection();
        const string sqlPagamentos = @"
            SELECT
                tc.Controle,
                tc.PEDIDO as Pedido,
                tc.RECEBIMENTO as Recebimento,
                tc.LkTipo,
                tc.DATA as Data,
                tc.TOTAL as Total,
                tc.VALOR as Valor,
                tc.PARCELA as Parcela,
                tc.CAIXA as Caixa,
                tc.LKCAIXA as LkCaixa,
                tc.OPERADOR as Operador,
                tc.LKOPERADOR as LkOperador,
                tc.HORA as Hora,
                tc.GERACONTA as GeraConta,
                tc.VENCIMENTO as Vencimento,
                tc.ATIVATROCO as AtivaTroco,
                tc.LKTROCO as LkTroco,
                tc.TIPOTROCO as TipoTroco,
                tc.VLTROCO as VlTroco,
                tc.idEmpresa as IdEmpresa,
                tc.LkConta,
                tc.Conta,
                tc.NumDoc,
                tc.divida as Divida,
                tc.VlFatura,
                tc.cAut as CAut
            FROM TabEst3C tc
            WHERE tc.PEDIDO = @pedidoNum
            ORDER BY tc.PARCELA, tc.Controle";

        var list = await conn.QueryAsync<FormaPagamento>(sqlPagamentos, new { pedidoNum });
        return list.ToList();
    }

    public Task SalvarPagamentosAsync(
        int pedidoNum,
        decimal totalPedido,
        IEnumerable<FormaPagamento> pagamentos,
        IDbConnection conn,
        IDbTransaction trans) => SalvarPagamentosAsync(pedidoNum, totalPedido, pagamentos, 2, conn, trans);

    public async Task SalvarPagamentosAsync(
        int pedidoNum,
        decimal totalPedido,
        IEnumerable<FormaPagamento> pagamentos,
        int idEmpresa,
        IDbConnection conn,
        IDbTransaction trans)
    {
        // 1. Remove pagamentos anteriores para atualização consistente
        await ExcluirPagamentosPorPedidoAsync(pedidoNum, conn, trans);

        var listaPagamentos = pagamentos.Where(p => p.Valor > 0).ToList();
        if (listaPagamentos.Count == 0) return;

        const string sqlGerarCodigosC = @"
            DECLARE @Codigos TABLE (Seq INT IDENTITY(1,1), Cod INT);
            DECLARE @i INT = 0, @NewCod INT, @UltimoCod INT = 0;
            SELECT @UltimoCod = ISNULL(MAX(Controle), 0) FROM TabEst3C;
            WHILE @i < @Qtd
            BEGIN
                SET @NewCod = NULL;
                BEGIN TRY
                    EXEC NewCod_TabEst3c @NewCod OUTPUT;
                END TRY
                BEGIN CATCH
                    SET @NewCod = NULL;
                END CATCH
                IF @NewCod IS NULL OR @NewCod <= @UltimoCod
                    SET @NewCod = @UltimoCod + 1;
                SET @UltimoCod = @NewCod;
                INSERT INTO @Codigos (Cod) VALUES (@NewCod);
                SET @i = @i + 1;
            END
            SELECT Cod FROM @Codigos ORDER BY Seq;";

        var codigos = (await conn.QueryAsync<int>(sqlGerarCodigosC, new { Qtd = listaPagamentos.Count }, transaction: trans)).ToList();

        const string sqlInsertC = @"
            INSERT INTO TabEst3C (
                Controle, PEDIDO, RECEBIMENTO, LkTipo, DATA,
                TOTAL, VALOR, PARCELA, CAIXA, LKCAIXA,
                OPERADOR, LKOPERADOR, HORA, GERACONTA, VENCIMENTO,
                ATIVATROCO, LKTROCO, TIPOTROCO, VLTROCO, idEmpresa,
                LkConta, Conta, NumDoc, divida, VlFatura, cAut
            ) VALUES (
                @Controle, @Pedido, @Recebimento, @LkTipo, @Data,
                @Total, @Valor, @Parcela, @Caixa, @LkCaixa,
                @Operador, @LkOperador, @Hora, @GeraConta, @Vencimento,
                @AtivaTroco, @LkTroco, @TipoTroco, @VlTroco, @IdEmpresa,
                @LkConta, @Conta, @NumDoc, @Divida, @VlFatura, @CAut
            );";

        DateTime hoje = DateTime.Today;
        string horaAtual = DateTime.Now.ToString("HH:mm");
        string numDocPadrao = pedidoNum.ToString();
        if (numDocPadrao.Length > 20) numDocPadrao = numDocPadrao.Substring(0, 20);
        decimal totalArred = Math.Round(totalPedido, 2);

        for (int idx = 0; idx < listaPagamentos.Count; idx++)
        {
            var pag = listaPagamentos[idx];
            pag.Controle = codigos[idx];
            pag.Pedido = pedidoNum;
            pag.Valor = Math.Round(pag.Valor, 2);
            pag.Total = totalArred;
            pag.NumDoc = numDocPadrao;
            pag.VlFatura = totalArred;
            pag.Divida = pag.Valor;

            if (pag.Data == default) pag.Data = hoje;
            if (pag.Vencimento == default) pag.Vencimento = hoje;
            if (string.IsNullOrEmpty(pag.Hora)) pag.Hora = horaAtual;
            pag.IdEmpresa = idEmpresa > 0 ? idEmpresa : (pag.IdEmpresa > 0 ? pag.IdEmpresa : 2);

            if (string.Equals(pag.Recebimento, "DINHEIRO", StringComparison.OrdinalIgnoreCase) || pag.LkTipo == 1)
            {
                if (string.IsNullOrWhiteSpace(pag.TipoTroco))
                    pag.TipoTroco = "DINHEIRO";
            }

            if (pag.Recebimento?.Length > 40) pag.Recebimento = pag.Recebimento.Substring(0, 40);
            if (pag.Caixa?.Length > 15) pag.Caixa = pag.Caixa.Substring(0, 15);
            if (pag.Operador?.Length > 15) pag.Operador = pag.Operador.Substring(0, 15);
            if (pag.Hora?.Length > 5) pag.Hora = pag.Hora.Substring(0, 5);
            if (pag.TipoTroco?.Length > 15) pag.TipoTroco = pag.TipoTroco.Substring(0, 15);
            if (pag.Conta?.Length > 10) pag.Conta = pag.Conta.Substring(0, 10);
            if (pag.CAut?.Length > 20) pag.CAut = pag.CAut.Substring(0, 20);
        }

        await conn.ExecuteAsync(sqlInsertC, listaPagamentos, transaction: trans);
    }

    public async Task ExcluirPagamentosPorPedidoAsync(int pedidoNum, IDbConnection conn, IDbTransaction trans)
    {
        const string sqlDelete = "DELETE FROM TabEst3C WHERE PEDIDO = @pedidoNum";
        await conn.ExecuteAsync(sqlDelete, new { pedidoNum }, transaction: trans);
    }

    /// <summary>
    /// Remove registros órfãos de TabEst3C cujo pedido já não existe mais em TabEst3A.
    /// </summary>
    public async Task<int> LimparPagamentosOrfaosAsync(IDbConnection conn, IDbTransaction trans)
    {
        const string sqlOrfaos = @"
            DELETE FROM TabEst3C 
            WHERE NOT EXISTS (
                SELECT 1 FROM TabEst3A ta WHERE ta.Pedido = TabEst3C.PEDIDO
            )";
        return await conn.ExecuteAsync(sqlOrfaos, transaction: trans);
    }
}
