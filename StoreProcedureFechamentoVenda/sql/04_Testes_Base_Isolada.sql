/* ============================================================================
   04_Testes_Base_Isolada.sql
   Compatibilidade: SQL Server 2008 R2+
   Objetivo: Roteiro e queries de conferencia/paridade para testar a
             dbo.sp_Venda_Finalizar em uma COPIA ISOLADA de testes.

   NAO EXECUTAR EM PRODUCAO.
   Substitua os numeros de pedidos (@PedidoTeste) por pedidos abertos
   (Venda = 0) preparados na sua base isolada de homologacao.
   ============================================================================ */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

/* ============================================================================
   BLOCO A: HELPER DE SNAPSHOT ANTES / DEPOIS DE UM PEDIDO
   Use este SELECT antes e depois de fechar o pedido (via SP ou via SERV.exe)
   para comparar campo a campo.
   ============================================================================ */
DECLARE @PedConf INT;
SET @PedConf = 0; /* <--- Informe o numero do pedido em teste */

IF @PedConf > 0
BEGIN
    SELECT 'TabEst3A' AS Tabela, Pedido, Status, Venda, Cancelada, TOTAL, DESCONTO, ACRESCIMO, VLPAGO, Entrada, Faturado, LkCliente, LkVendedor, LkTurno, DataTurno, LkCxFecha, FechamentoToken, FechamentoInicio
    FROM dbo.TabEst3A WITH (NOLOCK) WHERE Pedido = @PedConf;

    SELECT 'TabEst3B' AS Tabela, Controle, PEDIDO, LkProduto, Quantidade, VlUnitario, Total, Comissao, LkBaixa, lkVarejo_Atacado, DataInc, QtdSaldo
    FROM dbo.TabEst3B WITH (NOLOCK) WHERE PEDIDO = @PedConf;

    SELECT 'TabEst3C' AS Tabela, Controle, PEDIDO, RECEBIMENTO, LKTIPO, DATA, VENCIMENTO, VALOR, TOTAL, DIVIDA, VlFatura, GERACONTA, PARCELA, CONTA, LkConta, LKCAIXA, LKOPERADOR
    FROM dbo.TabEst3C WITH (NOLOCK) WHERE PEDIDO = @PedConf ORDER BY Controle;

    SELECT 'TabEst1' AS Tabela, e.Controle, e.CodInterno, e.Produto, e.Quantidade, e.QtdDepos, e.NaoSaiTabela, e.UltVenda
    FROM dbo.TabEst1 e WITH (NOLOCK)
    WHERE e.Controle IN (SELECT LkProduto FROM dbo.TabEst3B WITH (NOLOCK) WHERE PEDIDO = @PedConf);

    SELECT 'TabEst1Mov' AS Tabela, * FROM dbo.TabEst1Mov WITH (NOLOCK) WHERE Pedido = @PedConf;
    SELECT 'TabCx1'     AS Tabela, * FROM dbo.TabCx1     WITH (NOLOCK) WHERE LkEst3A = @PedConf;
    SELECT 'TabCr1'     AS Tabela, * FROM dbo.TabCr1     WITH (NOLOCK) WHERE LkEst3A = @PedConf;
    SELECT 'TabCr6'     AS Tabela, * FROM dbo.TabCr6     WITH (NOLOCK) WHERE LkEst3A = @PedConf;
    SELECT 'TabLog'     AS Tabela, * FROM dbo.TabLog     WITH (NOLOCK) WHERE PEDIDO  = @PedConf;
END
GO

/* ============================================================================
   BLOCO B: EXECUCAO DOS 8 CENARIOS DE TESTE
   Descomente e preencha os pedidos preparados na base isolada.
   ============================================================================ */

/* --- CENARIO 1: Venda Status 'V' a vista (1 ou multiplas formas) ---
DECLARE @Cod VARCHAR(30), @Msg VARCHAR(250), @Tok VARCHAR(36);
SET @Tok = CONVERT(VARCHAR(36), NEWID());
EXEC dbo.sp_Venda_Finalizar
    @Pedido = 999001, @IdEmpresa = 1, @LkUsuario = 1, @LkCaixa = 1,
    @Terminal = 'TESTE-SQL', @ConverterPreVenda = 0, @ConverterOrcamento = 0,
    @IdempotencyKey = @Tok, @CodigoResultado = @Cod OUTPUT, @Mensagem = @Msg OUTPUT;
SELECT @Cod AS Cod, @Msg AS Msg;
-- Esperado: OK_FINALIZADA; TabEst1 baixado; 1 TabEst1Mov por item fisico;
-- TabCx1 = 1 linha por TabEst3C (GeraConta=0); TabCx3.SALDO incrementado;
-- TabCr6 se LkCliente > 0; TabEst3A.Venda=1, Status='V'; TabLog gravado.
*/

/* --- CENARIO 2: Pre-venda 'P' bloqueada sem flag e convertida com flag ---
DECLARE @Cod VARCHAR(30), @Msg VARCHAR(250);
-- 2a) Sem flag -> deve bloquear
EXEC dbo.sp_Venda_Finalizar
    @Pedido = 999002, @IdEmpresa = 1, @LkUsuario = 1, @LkCaixa = 1,
    @Terminal = 'TESTE-SQL', @ConverterPreVenda = 0,
    @CodigoResultado = @Cod OUTPUT, @Mensagem = @Msg OUTPUT;
SELECT '2a' AS Teste, @Cod AS Cod, @Msg AS Msg; -- Esperado: STATUS_NAO_PERMITE

-- 2b) Com @ConverterPreVenda = 1 -> deve converter P -> V e finalizar
EXEC dbo.sp_Venda_Finalizar
    @Pedido = 999002, @IdEmpresa = 1, @LkUsuario = 1, @LkCaixa = 1,
    @Terminal = 'TESTE-SQL', @ConverterPreVenda = 1,
    @CodigoResultado = @Cod OUTPUT, @Mensagem = @Msg OUTPUT;
SELECT '2b' AS Teste, @Cod AS Cod, @Msg AS Msg; -- Esperado: OK_FINALIZADA
*/

/* --- CENARIO 3: Venda a prazo (GeraConta=1) e mista (entrada + N parcelas) ---
-- Conferir:
--   * TabCr1: 1 titulo por parcela GeraConta=1, PARCELA '01/NN'..'NN/NN',
--     Vencimento preservado, LkEst3C = TabEst3C.Controle, Comissao = PerComissao.
--   * TabCx1: entrada usando CFG_CONTAS.R_VenEntrada (se preenchida).
--   * TabCli.UltVenda = hoje; TabCli02.Receber + Faturado, SaldoLimite - Faturado.
*/

/* --- CENARIO 4: Configuracoes de estoque e caixa ---
-- 4a) CFG_VENDA.BloqueiaTotalizacaoEstoqueInsuficiente = 'S' com item sem saldo -> ESTOQUE_INSUFICIENTE (zero efeitos).
-- 4b) Item com LkBaixa = 1 (deposito) -> debita TabEst1.QtdDepos.
-- 4c) Item com lkVarejo_Atacado = 1 -> debita Quantidade * QtdAtacado.
-- 4d) Item servico (NaoSaiTabela = 1) -> NAO debita e NAO gera TabEst1Mov.
-- 4e) CFG_CAIXA.AberturaFechamento = 'S' com caixa fechado -> CAIXA_FECHADO (zero efeitos).
*/

/* --- CENARIO 5: Falha no meio da operacao (teste de atomicidade / rollback) ---
-- Prepare um pedido onde o estoque baixa normalmente, mas force erro no TabCr1/TabCx1
-- (ex.: temporariamente em base isolada com CHECK constraint de teste ou trigger RAISERROR).
-- Execute dbo.sp_Venda_Finalizar -> deve retornar ERR_SQL_EXCECAO.
-- Conferir: TabEst1.Quantidade, TabEst1Mov, TabCx1, TabCx3, TabCr1 e TabEst3A.Venda=0
-- permanecem 100% identicos ao snapshot ANTES.
*/

/* --- CENARIO 6: Repeticao apos timeout / perda de resposta (idempotencia) ---
DECLARE @Cod1 VARCHAR(30), @Msg1 VARCHAR(250), @Cod2 VARCHAR(30), @Msg2 VARCHAR(250), @Tok VARCHAR(36);
SET @Tok = CONVERT(VARCHAR(36), NEWID());
EXEC dbo.sp_Venda_Finalizar @Pedido = 999006, @IdEmpresa = 1, @LkUsuario = 1, @LkCaixa = 1,
    @IdempotencyKey = @Tok, @CodigoResultado = @Cod1 OUTPUT, @Mensagem = @Msg1 OUTPUT;
EXEC dbo.sp_Venda_Finalizar @Pedido = 999006, @IdEmpresa = 1, @LkUsuario = 1, @LkCaixa = 1,
    @IdempotencyKey = @Tok, @CodigoResultado = @Cod2 OUTPUT, @Mensagem = @Msg2 OUTPUT;
SELECT @Cod1 AS Chamada1, @Cod2 AS Chamada2;
-- Esperado: Chamada1 = OK_FINALIZADA, Chamada2 = OK_JA_FINALIZADA (MesmoToken = 1).
-- Conferir que TabEst1, TabEst1Mov, TabCx1, TabCx3 e TabCr1 NAO duplicaram!
*/

/* --- CENARIO 7: Concorrencia (2 sessoes SSMS simultaneas no mesmo pedido) ---
-- Sessao 1 e Sessao 2 disparam dbo.sp_Venda_Finalizar no mesmo instante para @Pedido = 999007.
-- Esperado: uma retorna OK_FINALIZADA e a outra retorna OK_JA_FINALIZADA (apos aguardar applock).
-- Zero duplicidade em TabEst1Mov, TabCx1, TabCr1, TabCr6.
*/

/* --- CENARIO 8: Convivencia com SERV.exe antigo ---
-- Com 01_Schema_Aditivo_Fechamento.sql + 02_sp_Venda_Finalizar.sql instalados e
-- CFG_VENDA.UsaSpFinalizaVenda = 'N':
-- Feche 1 venda a vista, 1 a prazo e 1 pre-venda pelo SERV.exe atual sem alteracao.
-- Esperado: zero erro de coluna, indice ou trigger.
*/
GO
