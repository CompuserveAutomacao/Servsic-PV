using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading.Tasks;
using Dapper;
using ServSic.Core.Data;
using ServSic.Core.Models;

namespace ServSic.Core.Services;

/// <summary>
/// Serviço responsável exclusivamente pelas operações nos itens do pedido/orçamento (TabEst3B).
/// Garante a gravação do vendedor associado ao usuário logado em cada item lançado.
/// </summary>
public class PedidoItemService
{
    public async Task<IReadOnlyList<PedidoItem>> ObterItensPorPedidoAsync(int lkEst3A)
    {
        using var conn = DbConnectionFactory.CreateConnection();
        const string sqlItens = @"
            SELECT
                tb.Controle,
                tb.LkEst3A,
                tb.PEDIDO as Pedido,
                tb.LkProduto,
                tb.CodInterno,
                tb.Produto,
                tb.Quantidade,
                tb.VlUnitario,
                tb.Desconto,
                tb.Acrescimo,
                tb.Total,
                tb.PrecoVenda,
                tb.PrCusto,
                tb.Unidade,
                tb.MARCA as Marca,
                tb.LkVendedor,
                tb.Vendedor,
                ISNULL(tb.Entrega, 0) as Entrega
            FROM TabEst3B tb
            WHERE tb.LkEst3A = @lkEst3A
            ORDER BY tb.Controle";

        var list = await conn.QueryAsync<PedidoItem>(sqlItens, new { lkEst3A });
        return list.ToList();
    }

    public async Task SalvarItensAsync(
        int lkEst3A,
        int pedidoNum,
        IEnumerable<PedidoItem> itens,
        int? lkVendedor,
        string? vendedor,
        int idEmpresa = 2,
        IDbConnection conn = null!,
        IDbTransaction trans = null!)
    {
        // 1. Remove itens anteriores para atualização atômica
        await ExcluirItensPorPedidoAsync(lkEst3A, pedidoNum, conn, trans);

        var listaItens = itens.ToList();
        if (listaItens.Count == 0) return;

        // 2. Pré-carrega dados fiscais e de custo faltantes da TabEst1 em uma única consulta
        var idsFaltantes = listaItens
            .Where(i => i.PrCusto <= 0 || i.Cfop == null || string.IsNullOrWhiteSpace(i.Cst) || string.IsNullOrWhiteSpace(i.CodOrigem))
            .Select(i => i.LkProduto)
            .Distinct()
            .ToList();

        var prodInfoMap = new Dictionary<int, dynamic>();
        if (idsFaltantes.Count > 0)
        {
            var prods = await conn.QueryAsync<dynamic>(
                "SELECT Controle, PrecoCusto, CodORIGEM, CFOP, CST, Quantidade, Peso FROM TabEst1 WHERE Controle IN @ids",
                new { ids = idsFaltantes }, transaction: trans);
            foreach (var p in prods)
                prodInfoMap[Convert.ToInt32(p.Controle)] = p;
        }

        // 3. Gera todos os códigos Controle em uma única chamada SQL garantindo unicidade
        const string sqlGerarCodigosB = @"
            DECLARE @Codigos TABLE (Seq INT IDENTITY(1,1), Cod INT);
            DECLARE @i INT = 0, @NewCod INT, @UltimoCod INT = 0;
            SELECT @UltimoCod = ISNULL(MAX(Controle), 0) FROM TabEst3B;
            WHILE @i < @Qtd
            BEGIN
                SET @NewCod = NULL;
                BEGIN TRY
                    EXEC NewCod_TabEst3b @NewCod OUTPUT;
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

        var codigos = (await conn.QueryAsync<int>(sqlGerarCodigosB, new { Qtd = listaItens.Count }, transaction: trans)).ToList();

        const string sqlInsertB = @"
            INSERT INTO TabEst3B (
                Controle, LkEst3A, PEDIDO, LkProduto, CodInterno, CodOrigem, Produto,
                Quantidade, VlUnitario, Desconto, Acrescimo, Total, PrecoVenda,
                PrCusto, Lucro, Unidade, MARCA, LkVendedor, Vendedor,
                DataInc, HoraIni, Venda_Servico, idEmpresa, CFOP, CST, CstECF,
                QtdSaldo, QtdReal, FracUN, FracQtd, FracQtdTotal, FracPreco,
                QtdAtacado, peso, servico, Cor, Localizacao,
                DescRateio, AcrescRateio, TotalLiquido, QtdDevolvida, lkPreco, LkGuiche, LkBaixa, lkVarejo_Atacado, Entrega
            ) VALUES (
                @Controle, @LkEst3A, @Pedido, @LkProduto, @CodInterno, @CodOrigem, @Produto,
                @Quantidade, @VlUnitario, @Desconto, @Acrescimo, @Total, @PrecoVenda,
                @PrCusto, @Lucro, @Unidade, @Marca, @LkVendedor, @Vendedor,
                @DataInc, @HoraIni, @Venda_Servico, @IdEmpresa, @Cfop, @Cst, @CstEcf,
                @QtdSaldo, @QtdReal, @FracUN, @FracQtd, @FracQtdTotal, @FracPreco,
                @QtdAtacado, @Peso, @Servico, @Cor, @Localizacao,
                @DescRateio, @AcrescRateio, @TotalLiquido, @QtdDevolvida, @LkPreco, @LkGuiche, @LkBaixa, @LkVarejo_Atacado, @Entrega
            );";

        var batchParams = new List<DynamicParameters>(listaItens.Count);
        DateTime hoje = DateTime.Today;
        string horaAtual = DateTime.Now.ToString("HH:mm");
        int empresaEfetiva = idEmpresa > 0 ? idEmpresa : 2;

        for (int idx = 0; idx < listaItens.Count; idx++)
        {
            var item = listaItens[idx];
            item.Controle = codigos[idx];
            item.LkEst3A = lkEst3A;
            item.Pedido = pedidoNum;
            item.LkVendedor = lkVendedor ?? item.LkVendedor;
            item.Vendedor = !string.IsNullOrWhiteSpace(vendedor) ? vendedor : item.Vendedor;

            if (prodInfoMap.TryGetValue(item.LkProduto, out var prodInfo))
            {
                if (item.PrCusto <= 0 && prodInfo.PrecoCusto != null) item.PrCusto = Convert.ToDecimal(prodInfo.PrecoCusto);
                if (string.IsNullOrWhiteSpace(item.CodOrigem) && prodInfo.CodORIGEM != null) item.CodOrigem = Convert.ToString(prodInfo.CodORIGEM);
                if ((item.Cfop == null || item.Cfop <= 0) && prodInfo.CFOP != null) item.Cfop = Convert.ToInt32(prodInfo.CFOP);
                if (string.IsNullOrWhiteSpace(item.Cst) && prodInfo.CST != null) item.Cst = Convert.ToString(prodInfo.CST);
                if (item.QtdSaldo <= 0 && prodInfo.Quantidade != null) item.QtdSaldo = Convert.ToDecimal(prodInfo.Quantidade);
                if (item.Peso <= 0 && prodInfo.Peso != null) item.Peso = Convert.ToDouble(prodInfo.Peso);
            }

            if (item.Cfop == null || item.Cfop <= 0) item.Cfop = 5405;

            string cstRaw = (item.Cst ?? string.Empty).Trim().ToUpperInvariant();
            string cstEcf = !string.IsNullOrWhiteSpace(item.CstEcf) ? item.CstEcf.Trim().ToUpperInvariant() : string.Empty;

            if (string.IsNullOrWhiteSpace(cstEcf))
                cstEcf = (cstRaw == "60" || cstRaw == "FF" || item.Cfop == 5405) ? "FF" : "01";
            item.CstEcf = cstEcf;

            int cstInt = int.TryParse(cstRaw, out int parsedCst)
                ? parsedCst
                : ((cstEcf == "FF" || item.Cfop == 5405) ? 60 : 102);
            item.Cst = cstInt.ToString();

            if (item.Produto?.Length > 80) item.Produto = item.Produto.Substring(0, 80);
            if (item.CodInterno?.Length > 20) item.CodInterno = item.CodInterno.Substring(0, 20);
            if (item.CodOrigem?.Length > 20) item.CodOrigem = item.CodOrigem.Substring(0, 20);
            if (item.Unidade?.Length > 2) item.Unidade = item.Unidade.Substring(0, 2);
            if (item.Marca?.Length > 20) item.Marca = item.Marca.Substring(0, 20);
            if (item.Vendedor?.Length > 30) item.Vendedor = item.Vendedor.Substring(0, 30);

            decimal lucro = Math.Round(item.Total - (item.PrCusto * item.Quantidade), 2);

            var parameters = new DynamicParameters(item);
            parameters.Add("PrecoVenda", item.VlUnitario);
            parameters.Add("Lucro", lucro);
            parameters.Add("IdEmpresa", empresaEfetiva);
            parameters.Add("CodOrigem", item.CodOrigem ?? string.Empty);
            parameters.Add("Cfop", item.Cfop);
            parameters.Add("Cst", cstInt);
            parameters.Add("CstEcf", item.CstEcf);
            parameters.Add("QtdSaldo", item.QtdSaldo);
            parameters.Add("DataInc", hoje);
            parameters.Add("HoraIni", horaAtual);
            parameters.Add("Venda_Servico", "I");
            parameters.Add("QtdReal", item.Quantidade);
            parameters.Add("FracUN", !string.IsNullOrWhiteSpace(item.Unidade) ? item.Unidade : "UN");
            parameters.Add("FracQtd", item.Quantidade);
            parameters.Add("FracQtdTotal", item.Quantidade);
            parameters.Add("FracPreco", 0m);
            parameters.Add("QtdAtacado", 1m);
            parameters.Add("Peso", item.Peso);
            parameters.Add("Servico", false);
            parameters.Add("Cor", string.Empty);
            parameters.Add("Localizacao", string.Empty);
            parameters.Add("DescRateio", 0m);
            parameters.Add("AcrescRateio", 0m);
            parameters.Add("TotalLiquido", 0m);
            parameters.Add("QtdDevolvida", 0m);
            parameters.Add("LkPreco", 1);
            parameters.Add("LkGuiche", 0);
            parameters.Add("LkBaixa", 0);
            parameters.Add("LkVarejo_Atacado", 0);
            parameters.Add("Entrega", item.Entrega.HasValue ? item.Entrega.Value : (item.IsEntrega ? 1 : 0));

            batchParams.Add(parameters);
        }

        await conn.ExecuteAsync(sqlInsertB, batchParams, transaction: trans);
    }

    public async Task ExcluirItensPorPedidoAsync(int lkEst3A, int? pedidoNum, IDbConnection conn, IDbTransaction trans)
    {
        // Isolamento estrito por LkEst3A (chave estrangeira de TabEst3A.Controle)
        const string sqlDelete = "DELETE FROM TabEst3B WHERE LkEst3A = @lkEst3A;";
        await conn.ExecuteAsync(sqlDelete, new { lkEst3A }, transaction: trans);
    }

    public Task ExcluirItensPorPedidoAsync(int lkEst3A, IDbConnection conn, IDbTransaction trans)
        => ExcluirItensPorPedidoAsync(lkEst3A, null, conn, trans);
}
