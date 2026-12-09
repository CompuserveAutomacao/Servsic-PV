/* ============================================================================
   02_sp_Venda_Finalizar.sql
   STATUS: PROTOTIPO / RASCUNHO PARA BASE ISOLADA DE TESTES
   Compatibilidade: SQL Server 2008 R2+
   Carimbo interno: SERVSIC_SP_VENDA_FINALIZAR_V1_RASCUNHO

   Responsabilidade:
     Motor transacional e idempotente de fechamento de venda no ServSic.
     Reutilizavel por Delphi (TVendaFechamentoFacade), Worker PIX e API Web.

   NAO executa dentro da transacao:
     TEF, PIX PSP, NFC-e (ServSic.DFe), impressao, gaveta, SMS/WhatsApp,
     Serv.sys e limpeza de TabEst3Lock. Isso fica no Facade da aplicacao.

   Pre-requisito:
     Executar 00_Auditoria_PreCheck.sql e 01_Schema_Aditivo_Fechamento.sql.
   ============================================================================ */
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

IF OBJECT_ID('dbo.sp_Venda_Finalizar', 'P') IS NOT NULL
    DROP PROCEDURE dbo.sp_Venda_Finalizar;
GO

CREATE PROCEDURE dbo.sp_Venda_Finalizar
    @Pedido              INT,
    @IdEmpresa           INT          = NULL,
    @LkUsuario           INT,
    @LkCaixa             INT          = NULL,
    @Terminal            VARCHAR(30)  = 'API',
    @ConverterPreVenda   BIT          = 0,
    @ConverterOrcamento  BIT          = 0,
    @IdempotencyKey      VARCHAR(36)  = NULL,
    @CodigoResultado     VARCHAR(30)  = NULL OUTPUT,
    @Mensagem            VARCHAR(250) = NULL OUTPUT
AS
BEGIN
    /* SERVSIC_SP_VENDA_FINALIZAR_V1_RASCUNHO */
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    DECLARE
        @TranLocal              BIT,
        @LockResource           NVARCHAR(255),
        @LockRet                INT,
        @QtdCab                 INT,
        @StatusAtual            VARCHAR(5),
        @VendaAtual             BIT,
        @CanceladaAtual         BIT,
        @EmpPedido              INT,
        @LkCliente              INT,
        @Cliente                VARCHAR(50),
        @LkVendedor             INT,
        @Contrato               INT,
        @Total                  FLOAT,
        @Desconto               FLOAT,
        @Acrescimo              FLOAT,
        @VlPago                 FLOAT,
        @VlBonus                FLOAT,
        @LkFidelidade           INT,
        @DataPedido             DATETIME,
        @TokenAtual             VARCHAR(36),
        @TokenFinal             VARCHAR(36),
        @Hoje                   DATE,
        @Agora                  DATETIME,
        @HoraStr                VARCHAR(8),
        @QtdItens               INT,
        @SomaItens              DECIMAL(18,2),
        @QtdPagtos              INT,
        @SomaPagtos             DECIMAL(18,2),
        @VlAvista               DECIMAL(18,2),
        @VlPrazo                DECIMAL(18,2),
        @TemPrazo               BIT,
        @TemAvista              BIT,
        @BloqSemEstoque         VARCHAR(5),
        @ConvOrcaCaixa          VARCHAR(5),
        @HabAbreFechaCx         VARCHAR(5),
        @CodContaEntrada        VARCHAR(10),
        @DataTurno              DATETIME,
        @LkTurno                INT,
        @CfgCartFid             VARCHAR(5),
        @CfgBonusSobVenda       VARCHAR(5),
        @CaixaEfetivo           INT,
        @CaixaDesc              VARCHAR(60),
        @LkCxFecha              INT,
        @NrAbertura             INT,
        @UsuarioNome            VARCHAR(30),
        @TotalComissao          FLOAT,
        @PerComissao            FLOAT,
        @FPerDesconto           FLOAT,
        @FVlDesconto            FLOAT,
        @QtdItensBaixados       INT,
        @QtdTitulosCr1          INT,
        @QtdTitulosCr6          INT,
        @QtdLancCaixa           INT,
        @ErrMsg                 NVARCHAR(4000);

    SET @TranLocal        = 0;
    SET @Hoje             = CAST(GETDATE() AS DATE);
    SET @Agora            = GETDATE();
    SET @HoraStr          = CONVERT(VARCHAR(8), @Agora, 108);
    SET @CodigoResultado  = 'ERR_INTERNO';
    SET @Mensagem         = 'Erro nao tratado ao finalizar pedido.';
    SET @QtdItensBaixados = 0;
    SET @QtdTitulosCr1    = 0;
    SET @QtdTitulosCr6    = 0;
    SET @QtdLancCaixa     = 0;

    IF ISNULL(@Pedido, 0) <= 0
    BEGIN
        SET @CodigoResultado = 'ERR_NAO_ENCONTRADO';
        SET @Mensagem        = 'Numero de pedido invalido.';
        SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
        RETURN 1;
    END

    IF ISNULL(@LkUsuario, 0) <= 0
        SET @LkUsuario = 1;

    SET @Terminal = LEFT(ISNULL(NULLIF(LTRIM(RTRIM(@Terminal)), ''), 'API'), 30);

    BEGIN TRY
        IF @@TRANCOUNT = 0
        BEGIN
            BEGIN TRAN;
            SET @TranLocal = 1;
        END
        ELSE
        BEGIN
            SAVE TRAN sp_Venda_Finalizar_SP;
        END

        /* 1) Lock exclusivo por pedido (mesmo recurso do Worker PIX: ServSicFechaPed_<Pedido>) */
        SET @LockResource = N'ServSicFechaPed_' + CONVERT(NVARCHAR(20), @Pedido);
        EXEC @LockRet = sp_getapplock
            @Resource    = @LockResource,
            @LockMode    = N'Exclusive',
            @LockOwner   = N'Transaction',
            @LockTimeout = 10000;

        IF @LockRet < 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'FECHAMENTO_EM_ANDAMENTO';
            SET @Mensagem        = 'Pedido em processamento em outro terminal ou requisicao. Tente novamente.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 2;
        END

        /* 2) Leitura bloqueante do cabecalho (TabEst3A) */
        SELECT @QtdCab = COUNT(*)
        FROM dbo.TabEst3A WITH (UPDLOCK, HOLDLOCK)
        WHERE Pedido = @Pedido
          AND (@IdEmpresa IS NULL OR ISNULL(idEmpresa, 1) = @IdEmpresa);

        IF @QtdCab = 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'ERR_NAO_ENCONTRADO';
            SET @Mensagem        = 'Pedido nao encontrado para a empresa informada.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 3;
        END

        IF @QtdCab > 1
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'AMBIGUOUS_PEDIDO';
            SET @Mensagem        = 'Existe mais de um registro para este pedido. Informe IdEmpresa.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 4;
        END

        SELECT
            @StatusAtual    = UPPER(LTRIM(RTRIM(ISNULL(Status, '')))),
            @VendaAtual     = ISNULL(Venda, 0),
            @CanceladaAtual = ISNULL(Cancelada, 0),
            @EmpPedido      = ISNULL(idEmpresa, 1),
            @LkCliente      = ISNULL(LkCliente, 0),
            @Cliente        = LEFT(ISNULL(Cliente, ''), 50),
            @LkVendedor     = ISNULL(LkVendedor, 0),
            @Contrato       = ISNULL(Contrato, 0),
            @Total          = ISNULL(TOTAL, 0),
            @Desconto       = ISNULL(DESCONTO, 0),
            @Acrescimo      = ISNULL(ACRESCIMO, 0),
            @VlPago         = ROUND(ISNULL(VLPAGO, 0), 2),
            @VlBonus        = ISNULL(VlBonus, 0),
            @LkFidelidade   = ISNULL(LkFidelidade, 0),
            @DataPedido     = ISNULL(Data, @Hoje),
            @TokenAtual     = FechamentoToken
        FROM dbo.TabEst3A WITH (UPDLOCK, HOLDLOCK)
        WHERE Pedido = @Pedido
          AND (@IdEmpresa IS NULL OR ISNULL(idEmpresa, 1) = @IdEmpresa);

        /* 2.1) Idempotencia: ja finalizado? */
        IF @VendaAtual = 1 AND @StatusAtual = 'V' AND @CanceladaAtual = 0
        BEGIN
            IF @TranLocal = 1 COMMIT TRAN;
            SET @CodigoResultado = 'OK_JA_FINALIZADA';
            SET @Mensagem        = 'Pedido ja estava finalizado.';
            SELECT
                @CodigoResultado AS CodigoResultado,
                @Mensagem        AS Mensagem,
                1                AS JaFinalizada,
                @Pedido          AS Pedido,
                @StatusAtual     AS Status,
                CAST(1 AS BIT)   AS Venda,
                @VlPago          AS VlPago,
                @TokenAtual      AS FechamentoToken,
                CASE WHEN @IdempotencyKey IS NOT NULL AND @TokenAtual = @IdempotencyKey THEN 1 ELSE 0 END AS MesmoToken;
            RETURN 0;
        END

        /* 2.2) Cancelado? */
        IF @CanceladaAtual = 1 OR @StatusAtual = 'C'
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'PEDIDO_CANCELADO';
            SET @Mensagem        = 'Pedido cancelado nao pode ser finalizado.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 5;
        END

        /* 3) Carregar configuracoes relevantes das tabelas CFG_* (equivalente a LerIni) */
        SET @BloqSemEstoque   = 'N';
        SET @ConvOrcaCaixa    = 'N';
        SET @HabAbreFechaCx   = 'N';
        SET @CodContaEntrada  = '';
        SET @DataTurno        = @Hoje;
        SET @LkTurno          = 1;
        SET @CfgCartFid       = 'N';
        SET @CfgBonusSobVenda = 'N';

        IF OBJECT_ID('dbo.CFG_VENDA', 'U') IS NOT NULL
        BEGIN
            IF COL_LENGTH('dbo.CFG_VENDA', 'BloqueiaTotalizacaoEstoqueInsuficiente') IS NOT NULL
                SELECT TOP 1 @BloqSemEstoque = UPPER(LTRIM(RTRIM(ISNULL(BloqueiaTotalizacaoEstoqueInsuficiente, 'N')))) FROM dbo.CFG_VENDA WITH (NOLOCK);
            IF COL_LENGTH('dbo.CFG_VENDA', 'ConverteOrcamentoEmVendaCaixa') IS NOT NULL
                SELECT TOP 1 @ConvOrcaCaixa = UPPER(LTRIM(RTRIM(ISNULL(ConverteOrcamentoEmVendaCaixa, 'N')))) FROM dbo.CFG_VENDA WITH (NOLOCK);
        END

        IF OBJECT_ID('dbo.CFG_CAIXA', 'U') IS NOT NULL
           AND COL_LENGTH('dbo.CFG_CAIXA', 'AberturaFechamento') IS NOT NULL
            SELECT TOP 1 @HabAbreFechaCx = UPPER(LTRIM(RTRIM(ISNULL(AberturaFechamento, 'N')))) FROM dbo.CFG_CAIXA WITH (NOLOCK);

        IF OBJECT_ID('dbo.CFG_CONTAS', 'U') IS NOT NULL
           AND COL_LENGTH('dbo.CFG_CONTAS', 'R_VenEntrada') IS NOT NULL
            SELECT TOP 1 @CodContaEntrada = LTRIM(RTRIM(ISNULL(R_VenEntrada, ''))) FROM dbo.CFG_CONTAS WITH (NOLOCK);

        IF OBJECT_ID('dbo.CFG_TURNO', 'U') IS NOT NULL
        BEGIN
            IF COL_LENGTH('dbo.CFG_TURNO', 'DATATURNO') IS NOT NULL
                SELECT TOP 1 @DataTurno = ISNULL(DATATURNO, @Hoje) FROM dbo.CFG_TURNO WITH (NOLOCK);
            IF COL_LENGTH('dbo.CFG_TURNO', 'NTURNO') IS NOT NULL
                SELECT TOP 1 @LkTurno = ISNULL(NULLIF(CAST(NTURNO AS INT), 0), 1) FROM dbo.CFG_TURNO WITH (NOLOCK);
        END

        IF OBJECT_ID('dbo.CFG_PDV', 'U') IS NOT NULL
           AND COL_LENGTH('dbo.CFG_PDV', 'CARTAOFIDELIDADE') IS NOT NULL
            SELECT TOP 1 @CfgCartFid = UPPER(LTRIM(RTRIM(ISNULL(CARTAOFIDELIDADE, 'N')))) FROM dbo.CFG_PDV WITH (NOLOCK);

        IF OBJECT_ID('dbo.CFG_CARTAOFIDELIDADE', 'U') IS NOT NULL
           AND COL_LENGTH('dbo.CFG_CARTAOFIDELIDADE', 'BonusVenda') IS NOT NULL
            SELECT TOP 1 @CfgBonusSobVenda = UPPER(LTRIM(RTRIM(ISNULL(BonusVenda, 'N')))) FROM dbo.CFG_CARTAOFIDELIDADE WITH (NOLOCK);

        /* 3.1) Validacao de status permitido (V, A, P->V ou O->V) */
        IF NOT (
               @StatusAtual IN ('V', 'A')
            OR (@StatusAtual = 'P' AND @ConverterPreVenda = 1)
            OR (@StatusAtual = 'O' AND @ConverterOrcamento = 1 AND @ConvOrcaCaixa = 'S')
        )
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'STATUS_NAO_PERMITE';
            SET @Mensagem        = 'Status atual (' + @StatusAtual + ') nao permite fechamento com os parametros informados.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 6;
        END

        /* 3.2) Validar itens e recalcular totais */
        SELECT
            @QtdItens  = COUNT(*),
            @SomaItens = CAST(ROUND(ISNULL(SUM(ISNULL(Total, 0)), 0), 2) AS DECIMAL(18,2))
        FROM dbo.TabEst3B WITH (UPDLOCK, ROWLOCK)
        WHERE PEDIDO = @Pedido;

        IF ISNULL(@QtdItens, 0) <= 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'SEM_ITENS';
            SET @Mensagem        = 'Pedido nao possui itens para finalizacao.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 7;
        END

        IF @VlPago < 0 OR @SomaItens < 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'TOTAL_INVALIDO';
            SET @Mensagem        = 'Valor total da venda invalido (negativo).';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 8;
        END

        /* 3.3) Validar pagamentos (TabEst3C) */
        SELECT
            @QtdPagtos  = COUNT(*),
            @SomaPagtos = CAST(ROUND(ISNULL(SUM(ISNULL(VALOR, 0)), 0), 2) AS DECIMAL(18,2)),
            @VlAvista   = CAST(ROUND(ISNULL(SUM(CASE WHEN ISNULL(GERACONTA, 0) = 0 THEN ISNULL(VALOR, 0) ELSE 0 END), 0), 2) AS DECIMAL(18,2)),
            @VlPrazo    = CAST(ROUND(ISNULL(SUM(CASE WHEN ISNULL(GERACONTA, 0) = 1 THEN ISNULL(VALOR, 0) ELSE 0 END), 0), 2) AS DECIMAL(18,2)),
            @TemPrazo   = CASE WHEN SUM(CASE WHEN ISNULL(GERACONTA, 0) = 1 AND ISNULL(VALOR, 0) > 0 THEN 1 ELSE 0 END) > 0 THEN 1 ELSE 0 END,
            @TemAvista  = CASE WHEN SUM(CASE WHEN ISNULL(GERACONTA, 0) = 0 AND ISNULL(VALOR, 0) > 0 THEN 1 ELSE 0 END) > 0 THEN 1 ELSE 0 END
        FROM dbo.TabEst3C WITH (UPDLOCK, ROWLOCK)
        WHERE PEDIDO = @Pedido;

        IF ISNULL(@QtdPagtos, 0) <= 0 OR (@SomaPagtos + 0.01 < CAST(@VlPago AS DECIMAL(18,2)))
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'PAGAMENTO_INSUFICIENTE';
            SET @Mensagem        = 'Formas de pagamento nao cobrem o valor a pagar da venda.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 9;
        END

        IF @TemPrazo = 1 AND @LkCliente <= 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'CLIENTE_OBRIGATORIO_PRAZO';
            SET @Mensagem        = 'Venda a prazo exige cliente identificado no pedido.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 10;
        END

        /* 3.4) Validar estoque insuficiente quando habilitado */
        IF @BloqSemEstoque = 'S'
        BEGIN
            IF EXISTS (
                SELECT 1
                FROM dbo.TabEst3B b
                INNER JOIN dbo.TabEst1 e WITH (UPDLOCK, ROWLOCK) ON e.Controle = b.LkProduto
                WHERE b.PEDIDO = @Pedido
                  AND ISNULL(e.NaoSaiTabela, 0) = 0
                  AND ISNULL(b.Quantidade, 0) > 0
                  AND (
                      CASE WHEN ISNULL(b.LkBaixa, 0) = 1 THEN ISNULL(e.QtdDepos, 0) ELSE ISNULL(e.Quantidade, 0) END
                      <
                      CASE WHEN ISNULL(b.lkVarejo_Atacado, 0) = 1
                           THEN ISNULL(b.Quantidade, 0) * ISNULL(NULLIF(e.QtdAtacado, 0), 1)
                           ELSE ISNULL(b.Quantidade, 0)
                      END
                  )
            )
            BEGIN
                IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
                SET @CodigoResultado = 'ESTOQUE_INSUFICIENTE';
                SET @Mensagem        = 'Existem produtos sem estoque suficiente para finalizar a venda.';
                SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
                RETURN 11;
            END
        END

        /* 3.5) Resolver caixa efetivo e validar abertura (TabCx5) quando houver lancamento a vista */
        SET @CaixaEfetivo = ISNULL(@LkCaixa, 0);
        IF @CaixaEfetivo <= 0
            SELECT TOP 1 @CaixaEfetivo = ISNULL(LKCAIXA, 0)
            FROM dbo.TabEst3C
            WHERE PEDIDO = @Pedido AND ISNULL(LKCAIXA, 0) > 0
            ORDER BY Controle;

        IF @CaixaEfetivo <= 0
            SET @CaixaEfetivo = 1;

        SET @LkCxFecha  = 0;
        SET @NrAbertura = 0;

        IF OBJECT_ID('dbo.TabCx5', 'U') IS NOT NULL
        BEGIN
            SELECT TOP 1
                @LkCxFecha  = Controle,
                @NrAbertura = ISNULL(NrAbertura, 0)
            FROM dbo.TabCx5 WITH (NOLOCK)
            WHERE LkCaixa = @CaixaEfetivo
              AND (Fechado <> 1 OR Fechado IS NULL)
              AND (Fecha <> 'S' OR Fecha IS NULL)
            ORDER BY Controle DESC;
        END

        IF @TemAvista = 1 AND @HabAbreFechaCx = 'S' AND ISNULL(@LkCxFecha, 0) <= 0
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'CAIXA_FECHADO';
            SET @Mensagem        = 'O caixa informado (' + CONVERT(VARCHAR(10), @CaixaEfetivo) + ') nao esta aberto.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 12;
        END

        IF ISNULL(@LkCxFecha, 0) <= 0
            SET @LkCxFecha = 1;

        SELECT TOP 1 @CaixaDesc = LEFT(ISNULL(DESCRICAO, 'CAIXA ' + CONVERT(VARCHAR(10), @CaixaEfetivo)), 60)
        FROM dbo.TabCx3 WITH (NOLOCK)
        WHERE Controle = @CaixaEfetivo;

        IF @CaixaDesc IS NULL SET @CaixaDesc = 'CAIXA ' + CONVERT(VARCHAR(10), @CaixaEfetivo);

        SELECT TOP 1 @UsuarioNome = LEFT(LTRIM(RTRIM(ISNULL(Usuario, 'SISTEMA'))), 30)
        FROM dbo.SERV WITH (NOLOCK)
        WHERE Controle = @LkUsuario;

        IF ISNULL(@UsuarioNome, '') = '' SET @UsuarioNome = 'SISTEMA';

        /* 4) Guarda contra estado parcial legado (crash anterior sem transacao) */
        IF EXISTS (SELECT 1 FROM dbo.TabEst1Mov WITH (UPDLOCK, ROWLOCK) WHERE Pedido = @Pedido AND ISNULL(LkOperacao, 1) = 1)
           OR EXISTS (SELECT 1 FROM dbo.TabCx1 WITH (UPDLOCK, ROWLOCK) WHERE LkEst3A = @Pedido AND OPERACAO = 'C')
           OR EXISTS (SELECT 1 FROM dbo.TabCr1 WITH (UPDLOCK, ROWLOCK) WHERE LkEst3A = @Pedido)
        BEGIN
            IF @TranLocal = 1 ROLLBACK TRAN; ELSE ROLLBACK TRAN sp_Venda_Finalizar_SP;
            SET @CodigoResultado = 'PEDIDO_PARCIAL_LEGADO';
            SET @Mensagem        = 'Pedido possui movimentacoes parciais anteriores com Venda=0. Requer conferencia antes de fechar.';
            SELECT @CodigoResultado AS CodigoResultado, @Mensagem AS Mensagem, 0 AS JaFinalizada, @Pedido AS Pedido;
            RETURN 13;
        END

        /* 5) Comissao e rateio de desconto sobre comissao em TabEst3B (Ven2006.pas:3947-3980) */
        SELECT @TotalComissao = ISNULL(SUM(ISNULL(Total, 0) * ISNULL(Comissao, 0) / 100.0), 0)
        FROM dbo.TabEst3B
        WHERE PEDIDO = @Pedido;

        SET @PerComissao = 0;
        IF @VlPago > 0
            SET @PerComissao = ROUND((@TotalComissao / @VlPago) * 100.0, 2, 1);

        IF @Desconto > 0 AND @Total > 0
        BEGIN
            SET @FPerDesconto = ROUND((@Desconto / @Total) * 100.0, 2, 1);
            IF @FPerDesconto > 0
            BEGIN
                SET @FVlDesconto = ROUND((100.0 - @FPerDesconto) / 100.0, 2);
                UPDATE dbo.TabEst3B
                   SET Comissao = @FVlDesconto * Comissao
                 WHERE PEDIDO = @Pedido
                   AND ISNULL(Comissao, 0) > 0;
            END
        END

        /* 6) Baixa de estoque item a item usando dbo.sp_Estoq_BaixaNew (ordem por LkProduto evita deadlock) */
        DECLARE @Itens TABLE (
            Seq             INT IDENTITY(1,1) PRIMARY KEY,
            IdLinha         INT,
            LkProduto       INT,
            CodInterno      VARCHAR(20),
            Quantidade      FLOAT,
            LkBaixa         INT,
            LkVarejoAtacado INT,
            DataInc         DATETIME
        );

        INSERT INTO @Itens (IdLinha, LkProduto, CodInterno, Quantidade, LkBaixa, LkVarejoAtacado, DataInc)
        SELECT
            ISNULL(b.Controle, 0),
            b.LkProduto,
            LEFT(ISNULL(e.CodInterno, ''), 20),
            ISNULL(b.Quantidade, 0),
            ISNULL(b.LkBaixa, 0),
            ISNULL(b.lkVarejo_Atacado, 0),
            b.DataInc
        FROM dbo.TabEst3B b
        INNER JOIN dbo.TabEst1 e ON e.Controle = b.LkProduto
        WHERE b.PEDIDO = @Pedido
          AND ISNULL(e.NaoSaiTabela, 0) = 0
          AND ISNULL(b.Quantidade, 0) <> 0
        ORDER BY b.LkProduto ASC, ISNULL(b.Controle, 0) ASC;

        DECLARE
            @SeqItem        INT,
            @MaxItem        INT,
            @IdLinha3B      INT,
            @LkProd         INT,
            @CodInt         VARCHAR(20),
            @QtdItem        FLOAT,
            @BaixaDep       INT,
            @VarAtac        INT,
            @DtIncItem      DATETIME,
            @SaldoAntItem   FLOAT;

        SELECT @SeqItem = 1, @MaxItem = ISNULL(MAX(Seq), 0) FROM @Itens;

        WHILE @SeqItem <= @MaxItem
        BEGIN
            SELECT
                @IdLinha3B = IdLinha,
                @LkProd    = LkProduto,
                @CodInt    = CodInterno,
                @QtdItem   = Quantidade,
                @BaixaDep  = LkBaixa,
                @VarAtac   = LkVarejoAtacado,
                @DtIncItem = DataInc
            FROM @Itens
            WHERE Seq = @SeqItem;

            /* Bloqueia linha do produto antes da SP legada ler/atualizar */
            SELECT @SaldoAntItem = ISNULL(Quantidade, 0) + ISNULL(QtdDepos, 0)
            FROM dbo.TabEst1 WITH (UPDLOCK, ROWLOCK)
            WHERE Controle = @LkProd;

            EXEC dbo.sp_Estoq_BaixaNew
                @IdEmpresa       = @EmpPedido,
                @LkProduto       = @LkProd,
                @CodInterno      = @CodInt,
                @Pedido          = @Pedido,
                @Operacao        = 1,
                @LkUsuario       = @LkUsuario,
                @LkVarejoAtacado = @VarAtac,
                @BaixaDeposito   = @BaixaDep,
                @Quantidade      = @QtdItem,
                @Terminal        = @Terminal,
                @LkTipoMov       = 1,
                @LkCliFor        = @LkCliente,
                @QtdSaldoAnterior = @SaldoAntItem OUTPUT;

            UPDATE dbo.TabEst1
               SET UltVenda = @Agora
             WHERE Controle = @LkProd;

            IF @DtIncItem IS NULL OR CAST(@DtIncItem AS DATE) <> @Hoje
            BEGIN
                UPDATE dbo.TabEst3B
                   SET DataInc  = @Hoje,
                       QtdSaldo = @SaldoAntItem
                 WHERE PEDIDO    = @Pedido
                   AND LkProduto = @LkProd
                   AND (@IdLinha3B = 0 OR Controle = @IdLinha3B);
            END

            SET @QtdItensBaixados = @QtdItensBaixados + 1;
            SET @SeqItem = @SeqItem + 1;
        END

        /* 7) Lancamentos em Contas a Receber (TabCr1/TabCr6) e Caixa (TabCx1/TabCx3) */
        UPDATE dbo.TabEst3C
           SET DATA = @Hoje
         WHERE PEDIDO = @Pedido
           AND (DATA IS NULL OR CAST(DATA AS DATE) <> @Hoje);

        DECLARE @Pagtos TABLE (
            Seq         INT IDENTITY(1,1) PRIMARY KEY,
            Controle3C  INT,
            Valor       FLOAT,
            Total3C     FLOAT,
            Divida3C    FLOAT,
            VlFatura3C  FLOAT,
            AtivaTroco  INT,
            GeraConta   BIT,
            Vencimento  DATETIME,
            LkTipo      INT,
            LkConta     INT,
            Conta       VARCHAR(10),
            NumDoc      VARCHAR(20),
            LkOperador  INT,
            LkCaixa3C   INT,
            Banco       VARCHAR(30),
            Agencia     VARCHAR(20),
            ContaBan    VARCHAR(20),
            NCheque     VARCHAR(20),
            Emitente    VARCHAR(40),
            ObsCheq     VARCHAR(40)
        );

        INSERT INTO @Pagtos (
            Controle3C, Valor, Total3C, Divida3C, VlFatura3C, AtivaTroco, GeraConta,
            Vencimento, LkTipo, LkConta, Conta, NumDoc, LkOperador, LkCaixa3C,
            Banco, Agencia, ContaBan, NCheque, Emitente, ObsCheq
        )
        SELECT
            ISNULL(Controle, 0),
            ISNULL(VALOR, 0),
            ISNULL(TOTAL, 0),
            ISNULL(DIVIDA, ISNULL(VALOR, 0)),
            ISNULL(VlFatura, ISNULL(VALOR, 0)),
            ISNULL(ATIVATROCO, 0),
            ISNULL(GERACONTA, 0),
            ISNULL(VENCIMENTO, @Hoje),
            ISNULL(LKTIPO, 0),
            ISNULL(LkConta, 0),
            LEFT(ISNULL(CONTA, ''), 10),
            LEFT(ISNULL(NUMDOC, CONVERT(VARCHAR(20), @Pedido)), 20),
            ISNULL(NULLIF(LKOPERADOR, 0), @LkUsuario),
            ISNULL(NULLIF(LKCAIXA, 0), @CaixaEfetivo),
            LEFT(ISNULL(Banco, ''), 30),
            LEFT(ISNULL(Agencia, ''), 20),
            LEFT(ISNULL(ContaBan, ''), 20),
            LEFT(ISNULL(N_Cheque, ''), 20),
            LEFT(ISNULL(Emitente, ''), 40),
            LEFT(ISNULL(ObsCheq, ''), 40)
        FROM dbo.TabEst3C
        WHERE PEDIDO = @Pedido
        ORDER BY ISNULL(Controle, 0) ASC;

        DECLARE
            @SeqPag         INT,
            @MaxPag         INT,
            @ParcStr        VARCHAR(10),
            @Ctrl3C         INT,
            @PValor         FLOAT,
            @PTotal         FLOAT,
            @PDivida        FLOAT,
            @PVlFat         FLOAT,
            @PAtivaTroco    INT,
            @PGeraConta     BIT,
            @PVenc          DATETIME,
            @PLkTipo        INT,
            @PLkConta       INT,
            @PConta         VARCHAR(10),
            @PNumDoc        VARCHAR(20),
            @PLkOp          INT,
            @PLkCx          INT,
            @PBanco         VARCHAR(30),
            @PAgencia       VARCHAR(20),
            @PContaBan      VARCHAR(20),
            @PNCheque       VARCHAR(20),
            @PEmitente      VARCHAR(40),
            @PObsCheq       VARCHAR(40),
            @NewCod         INT,
            @LockSeqRet     INT,
            @ContaCaixa     VARCHAR(10),
            @LkContaCx      INT,
            @SaldoAntCx     FLOAT,
            @SaldoNovoCx    FLOAT,
            @LkSaldoAntCx   INT,
            @HistCaixa      VARCHAR(40);

        SELECT @SeqPag = 1, @MaxPag = ISNULL(MAX(Seq), 0) FROM @Pagtos;

        WHILE @SeqPag <= @MaxPag
        BEGIN
            SELECT
                @Ctrl3C      = Controle3C,
                @PValor      = Valor,
                @PTotal      = Total3C,
                @PDivida     = Divida3C,
                @PVlFat      = VlFatura3C,
                @PAtivaTroco = AtivaTroco,
                @PGeraConta  = GeraConta,
                @PVenc       = Vencimento,
                @PLkTipo     = LkTipo,
                @PLkConta    = LkConta,
                @PConta      = Conta,
                @PNumDoc     = CASE WHEN @Contrato > 0 THEN CONVERT(VARCHAR(20), @Contrato) ELSE NumDoc END,
                @PLkOp       = LkOperador,
                @PLkCx       = LkCaixa3C,
                @PBanco      = Banco,
                @PAgencia    = Agencia,
                @PContaBan   = ContaBan,
                @PNCheque    = NCheque,
                @PEmitente   = Emitente,
                @PObsCheq    = ObsCheq
            FROM @Pagtos
            WHERE Seq = @SeqPag;

            SET @ParcStr = RIGHT('00' + CONVERT(VARCHAR(4), @SeqPag), 2) + '/' + RIGHT('00' + CONVERT(VARCHAR(4), @MaxPag), 2);

            IF @PValor > 0
            BEGIN
                /* 7.1) Contas a Receber a Prazo (TabCr1) */
                IF @PGeraConta = 1 AND @LkCliente > 0
                BEGIN
                    EXEC @LockSeqRet = sp_getapplock @Resource = N'ServSicNewCod_TabCr1', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
                    IF @LockSeqRet < 0 RAISERROR('Timeout ao gerar sequencial de TabCr1.', 16, 1);

                    SELECT @NewCod = ISNULL(MAX(Controle), 0) + 1 FROM dbo.TabCr1 WITH (UPDLOCK, HOLDLOCK);

                    INSERT INTO dbo.TabCr1 (
                        Controle, DATA, NUMDOC, DEVEDOR, LkCliente, TagCliente,
                        Valor, Vencimento, ORIGEM, DIVIDA, TotalPago, PARCELA,
                        LkEst3A, LkEst3C, LkConta, LkBanco, CONTA, LkVendedor,
                        VlFatura, Banco, Agencia, ContaBan, N_cheque, Emitente,
                        ObsCheq, Comissao, LkCaixa, LkCxFecha, idEmpresa, Contrato
                    )
                    VALUES (
                        @NewCod, @Hoje, LEFT(@PNumDoc, 20), LEFT(@Cliente, 50), @LkCliente, 0,
                        @PValor, @PVenc, LEFT('Pedido: ' + CONVERT(VARCHAR(20), @Pedido), 40),
                        @PValor, 0, @ParcStr,
                        @Pedido, CASE WHEN @Ctrl3C > 0 THEN @Ctrl3C ELSE NULL END,
                        @PLkConta, @PLkTipo, LEFT(@PConta, 10), @LkVendedor,
                        CASE WHEN @PAtivaTroco = 1 THEN @PTotal ELSE CASE WHEN @PVlFat > 0 THEN @PVlFat ELSE @PValor END END,
                        @PBanco, @PAgencia, @PContaBan, @PNCheque, @PEmitente,
                        @PObsCheq, @PerComissao, @CaixaEfetivo, @LkCxFecha, @EmpPedido,
                        CASE WHEN @Contrato > 0 THEN @Contrato ELSE NULL END
                    );

                    SET @QtdTitulosCr1 = @QtdTitulosCr1 + 1;
                END
                /* 7.2) Historico a Vista (TabCr6) + Caixa (TabCx1 / TabCx3) */
                ELSE IF @PGeraConta = 0
                BEGIN
                    IF @LkCliente > 0 AND OBJECT_ID('dbo.TabCr6', 'U') IS NOT NULL
                    BEGIN
                        EXEC @LockSeqRet = sp_getapplock @Resource = N'ServSicNewCod_TabCr6', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
                        IF @LockSeqRet < 0 RAISERROR('Timeout ao gerar sequencial de TabCr6.', 16, 1);

                        SELECT @NewCod = ISNULL(MAX(Controle), 0) + 1 FROM dbo.TabCr6 WITH (UPDLOCK, HOLDLOCK);

                        INSERT INTO dbo.TabCr6 (
                            Controle, DATA, NUMDOC, DEVEDOR, LkCliente, TagCliente,
                            Valor, Vencimento, ORIGEM, TotalPago, DataQuita, PARCELA,
                            LkEst3A, CONTA, LkBanco, LkVendedor, VlFatura,
                            Banco, Agencia, ContaBan, N_cheque, Emitente, ObsCheq,
                            Comissao, LkCaixa
                        )
                        VALUES (
                            @NewCod, @Hoje, LEFT(@PNumDoc, 20), LEFT(@Cliente, 50), @LkCliente, 0,
                            @PValor, @PVenc, LEFT('Pedido: ' + CONVERT(VARCHAR(20), @Pedido), 40),
                            CASE WHEN @PAtivaTroco = 1 THEN @PTotal ELSE @PValor END,
                            @Hoje, @ParcStr,
                            @Pedido, LEFT(@PConta, 10), @PLkTipo, @LkVendedor,
                            CASE WHEN @PAtivaTroco = 1 THEN @PTotal ELSE CASE WHEN @PVlFat > 0 THEN @PVlFat ELSE @PValor END END,
                            @PBanco, @PAgencia, @PContaBan, @PNCheque, @PEmitente, @PObsCheq,
                            @PerComissao, @CaixaEfetivo
                        );

                        SET @QtdTitulosCr6 = @QtdTitulosCr6 + 1;
                    END

                    /* Conta do caixa: se houver faturado + CFG_CONTAS.R_VenEntrada preenchida, usa R_VenEntrada */
                    IF @VlPrazo > 0 AND @CodContaEntrada <> ''
                        SET @ContaCaixa = @CodContaEntrada;
                    ELSE
                        SET @ContaCaixa = @PConta;

                    SET @LkContaCx = @PLkConta;
                    IF ISNULL(@LkContaCx, 0) <= 0 OR @ContaCaixa <> @PConta
                        SELECT TOP 1 @LkContaCx = Controle
                        FROM dbo.TabCx2 WITH (NOLOCK)
                        WHERE CODIGO = @ContaCaixa;

                    SET @LkContaCx = ISNULL(@LkContaCx, 0);

                    /* Lock exclusivo na linha do caixa (TabCx3) + sequencial seguro de TabCx1 */
                    EXEC @LockSeqRet = sp_getapplock @Resource = N'ServSicNewCod_TabCx1', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 10000;
                    IF @LockSeqRet < 0 RAISERROR('Timeout ao gerar sequencial de TabCx1.', 16, 1);

                    SELECT @NewCod = ISNULL(MAX(Controle), 0) + 1 FROM dbo.TabCx1 WITH (UPDLOCK, HOLDLOCK);

                    SET @SaldoAntCx   = 0;
                    SET @LkSaldoAntCx = 0;

                    SELECT
                        @SaldoAntCx   = ISNULL(SALDO, 0),
                        @LkSaldoAntCx = ISNULL(LkCx1, 0)
                    FROM dbo.TabCx3 WITH (UPDLOCK, ROWLOCK)
                    WHERE Controle = @CaixaEfetivo;

                    SET @SaldoNovoCx = @SaldoAntCx + @PValor;
                    SET @HistCaixa   = LEFT('Venda N. ' + CONVERT(VARCHAR(15), @Pedido) + ' - ' + REPLACE(@Cliente, '"', ''), 40);

                    INSERT INTO dbo.TabCx1 (
                        Controle, DATA, HISTORICO, NUMDOC, VALOR, OPERACAO,
                        LkConta, LkCaixa, LkUser, LkEst3A, RECEITA, DESPESA, SALDO,
                        HORA, LkTipo, Conta, DATATURNO, LKTURNO, LKvendedor, Comissao,
                        idEmpresa, SaldoAnterior, lkSaldoAnterior, LkCxFecha,
                        LkTipoLanca, NrAbertura, LkControle
                    )
                    VALUES (
                        @NewCod, @Hoje, @HistCaixa, LEFT(CONVERT(VARCHAR(15), @Pedido), 10),
                        @PValor, 'C',
                        @LkContaCx, @CaixaEfetivo, @PLkOp, @Pedido, @PValor, 0, @SaldoNovoCx,
                        LEFT(@HoraStr, 5), @PLkTipo, LEFT(@ContaCaixa, 5), @DataTurno, @LkTurno,
                        @LkVendedor, @PerComissao,
                        @EmpPedido, @SaldoAntCx, @LkSaldoAntCx, @LkCxFecha,
                        1, @NrAbertura, CASE WHEN @Ctrl3C > 0 THEN @Ctrl3C ELSE NULL END
                    );

                    UPDATE dbo.TabCx3
                       SET SALDO         = @SaldoNovoCx,
                           SaldoAnterior = @SaldoAntCx,
                           LkCx1         = @NewCod
                     WHERE Controle = @CaixaEfetivo;

                    SET @QtdLancCaixa = @QtdLancCaixa + 1;
                END
            END

            SET @SeqPag = @SeqPag + 1;
        END

        /* 8) Cliente, Limite e Cartao Fidelidade */
        IF @LkCliente > 0
        BEGIN
            UPDATE dbo.TabCli
               SET UltVenda = @Hoje
             WHERE Controle = @LkCliente;

            IF @VlPrazo > 0
            BEGIN
                UPDATE dbo.TabCli02
                   SET RECEBER      = ISNULL(RECEBER, 0) + @VlPrazo,
                       SALDOLIMITE  = ISNULL(SALDOLIMITE, 0) - @VlPrazo,
                       ULTIMACOMPRA = @Hoje
                 WHERE LkCliente = @LkCliente;
            END
        END

        IF @CfgCartFid = 'S' AND @CfgBonusSobVenda = 'S' AND @VlBonus > 0 AND @LkFidelidade > 0
           AND OBJECT_ID('dbo.TabCli05', 'U') IS NOT NULL
        BEGIN
            UPDATE dbo.TabCli05
               SET VlBonus       = ISNULL(VlBonus, 0) + @VlBonus,
                   ValorUltBonus = @VlBonus,
                   DataUltBonus  = @Hoje,
                   Registros     = ISNULL(Registros, 0) + 1
             WHERE Controle = @LkFidelidade;
        END

        /* 9) Confirmacao final em TabEst3A (dispara trigger TT_VENDA_RATEIO_DESCONTO dentro da transacao) */
        SET @TokenFinal = COALESCE(NULLIF(LTRIM(RTRIM(@IdempotencyKey)), ''), CONVERT(VARCHAR(36), NEWID()));

        UPDATE dbo.TabEst3A
           SET Venda            = 1,
               Status           = 'V',
               Data             = @Hoje,
               HoraIni          = CASE WHEN HoraIni IS NULL OR LTRIM(RTRIM(HoraIni)) = '' THEN LEFT(@HoraStr, 5) ELSE HoraIni END,
               Entrada          = @VlAvista,
               Faturado         = @VlPrazo,
               LkTurno          = @CaixaEfetivo,
               DataTurno        = @Hoje,
               LkCxFecha        = @LkCxFecha,
               FechamentoToken  = @TokenFinal,
               FechamentoInicio = @Agora
         WHERE Pedido = @Pedido
           AND (@IdEmpresa IS NULL OR ISNULL(idEmpresa, 1) = @IdEmpresa)
           AND ISNULL(Venda, 0) = 0;

        IF @@ROWCOUNT <> 1
            RAISERROR('Falha de concorrencia ao confirmar fechamento de TabEst3A.', 16, 1);

        /* 10) Auditoria em TabLog (e TabLogNew se existir) */
        IF OBJECT_ID('dbo.TabLog', 'U') IS NOT NULL
        BEGIN
            INSERT INTO dbo.TabLog (PEDIDO, DATA, HORA, USUARIO, ACAO, TAREFA, TERMINAL, CAIXA)
            VALUES (
                @Pedido, @Hoje, LEFT(@HoraStr, 5), LEFT(@UsuarioNome, 20), 'VENDA',
                LEFT('FINALIZA VENDA (SP) | TOTAL: ' + CONVERT(VARCHAR(20), @VlPago) + ' - CLIENTE: ' + @Cliente + ' | TOKEN: ' + @TokenFinal, 200),
                LEFT(@Terminal, 20), LEFT(@CaixaDesc, 20)
            );
        END

        IF OBJECT_ID('dbo.TabLogNew', 'U') IS NOT NULL
        BEGIN
            INSERT INTO dbo.TabLogNew (data, terminal, usuario, setor, acao, operacao, descricao, pedido, caixa, valor, software, form, jsonAdicional, windowsUser)
            VALUES (
                @Agora, LEFT(@Terminal, 30), LEFT(@UsuarioNome, 30), 'tsVenda', 'taInclusao',
                'FECHAMENTO VENDA SP',
                LEFT('FINALIZA pedido ' + CONVERT(VARCHAR(15), @Pedido) + ' VLPAGO ' + CONVERT(VARCHAR(20), @VlPago), 200),
                @Pedido, LEFT(@CaixaDesc, 30), @VlPago, 'tswServsic', 'dbo.sp_Venda_Finalizar',
                '{"pedido":' + CONVERT(VARCHAR(15), @Pedido) + ',"token":"' + @TokenFinal + '","origem":"' + REPLACE(@Terminal, '"', '') + '"}',
                LEFT(@UsuarioNome, 50)
            );
        END

        IF @TranLocal = 1 COMMIT TRAN;

        SET @CodigoResultado = 'OK_FINALIZADA';
        SET @Mensagem        = 'Venda finalizada com sucesso.';

        SELECT
            @CodigoResultado  AS CodigoResultado,
            @Mensagem         AS Mensagem,
            0                 AS JaFinalizada,
            @Pedido           AS Pedido,
            'V'               AS Status,
            CAST(1 AS BIT)    AS Venda,
            @VlPago           AS VlPago,
            @VlAvista         AS Entrada,
            @VlPrazo          AS Faturado,
            @QtdItensBaixados AS QtdItensBaixados,
            @QtdTitulosCr1    AS QtdTitulosCr1,
            @QtdTitulosCr6    AS QtdTitulosCr6,
            @QtdLancCaixa     AS QtdLancCaixa,
            @TokenFinal       AS FechamentoToken;

        RETURN 0;
    END TRY
    BEGIN CATCH
        IF @TranLocal = 1 AND @@TRANCOUNT > 0
            ROLLBACK TRAN;
        ELSE IF @TranLocal = 0 AND @@TRANCOUNT > 0 AND XACT_STATE() = 1
            ROLLBACK TRAN sp_Venda_Finalizar_SP;

        SET @ErrMsg          = ERROR_MESSAGE();
        SET @CodigoResultado = 'ERR_SQL_EXCECAO';
        SET @Mensagem        = LEFT('Erro ao finalizar venda: ' + ISNULL(@ErrMsg, 'desconhecido'), 250);

        SELECT
            @CodigoResultado AS CodigoResultado,
            @Mensagem        AS Mensagem,
            0                AS JaFinalizada,
            @Pedido          AS Pedido,
            ERROR_NUMBER()   AS SqlErrorNumber,
            ERROR_LINE()     AS SqlErrorLine;

        RETURN -1;
    END CATCH
END
GO
