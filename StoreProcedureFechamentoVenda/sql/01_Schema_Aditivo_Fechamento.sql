/* ============================================================================
   01_Schema_Aditivo_Fechamento.sql
   Compatibilidade: SQL Server 2008 R2+
   Natureza: 100% ADITIVO e IDEMPOTENTE (nao remove nem altera colunas legadas).
   Seguro para convivencia com versoes antigas do SERV.exe / PDVSUP.exe.

   Alinha e expande Scripts/Copia_Teste/2026_12_02_Fechamento_Schema_ADITIVO.sql:
     1) TabEst3A.FechamentoToken   VARCHAR(36) NULL
     2) TabEst3A.FechamentoInicio  DATETIME    NULL
     3) TabCr1.LkEst3C             INT         NULL
     4) TabCx1.LkControle          INT         NULL (se ainda nao existir)
     5) Indice unico filtrado em TabCr1 (LkEst3A, LkEst3C)
     6) Indice unico filtrado em TabCx1 (LkEst3A, LkControle) para Operacao='C'
     7) Feature flag CFG_VENDA.UsaSpFinalizaVenda VARCHAR(1) NULL (padrao 'N')
   ============================================================================ */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

BEGIN TRY
    BEGIN TRAN;

    /* 1) Token e timestamp de fechamento em TabEst3A */
    IF COL_LENGTH('dbo.TabEst3A', 'FechamentoToken') IS NULL
    BEGIN
        ALTER TABLE dbo.TabEst3A ADD FechamentoToken VARCHAR(36) NULL;
        PRINT 'Adicionada coluna dbo.TabEst3A.FechamentoToken';
    END

    IF COL_LENGTH('dbo.TabEst3A', 'FechamentoInicio') IS NULL
    BEGIN
        ALTER TABLE dbo.TabEst3A ADD FechamentoInicio DATETIME NULL;
        PRINT 'Adicionada coluna dbo.TabEst3A.FechamentoInicio';
    END

    /* 2) Vinculo da parcela de origem (TabEst3C.Controle) em TabCr1 */
    IF COL_LENGTH('dbo.TabCr1', 'LkEst3C') IS NULL
    BEGIN
        ALTER TABLE dbo.TabCr1 ADD LkEst3C INT NULL;
        PRINT 'Adicionada coluna dbo.TabCr1.LkEst3C';
    END

    /* 3) Vinculo da forma de pagamento (TabEst3C.Controle) em TabCx1 */
    IF COL_LENGTH('dbo.TabCx1', 'LkControle') IS NULL
    BEGIN
        ALTER TABLE dbo.TabCx1 ADD LkControle INT NULL;
        PRINT 'Adicionada coluna dbo.TabCx1.LkControle';
    END

    /* 4) Feature flag de ativacao gradual / kill switch em CFG_VENDA */
    IF OBJECT_ID('dbo.CFG_VENDA', 'U') IS NOT NULL
       AND COL_LENGTH('dbo.CFG_VENDA', 'UsaSpFinalizaVenda') IS NULL
    BEGIN
        ALTER TABLE dbo.CFG_VENDA ADD UsaSpFinalizaVenda VARCHAR(1) NULL;
        PRINT 'Adicionada coluna dbo.CFG_VENDA.UsaSpFinalizaVenda';
    END

    COMMIT TRAN;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRAN;
    DECLARE @ErrMsg NVARCHAR(4000);
    SET @ErrMsg = ERROR_MESSAGE();
    RAISERROR(@ErrMsg, 16, 1);
    RETURN;
END CATCH;
GO

/* Inicializa flag para 'N' onde estiver NULL (executa em batch separado apos ALTER TABLE) */
SET NOCOUNT ON;
IF OBJECT_ID('dbo.CFG_VENDA', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CFG_VENDA', 'UsaSpFinalizaVenda') IS NOT NULL
BEGIN
    UPDATE dbo.CFG_VENDA
       SET UsaSpFinalizaVenda = 'N'
     WHERE UsaSpFinalizaVenda IS NULL;
    PRINT 'Flag CFG_VENDA.UsaSpFinalizaVenda garantida como N (desativada por padrao).';
END
GO

/* 5) Indice unico filtrado em TabCr1 (linhas legadas com LkEst3C NULL ficam fora) */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.TabCr1')
      AND name = 'IX_TabCr1_LkEst3A_LkEst3C_UQ'
)
BEGIN
    CREATE UNIQUE NONCLUSTERED INDEX IX_TabCr1_LkEst3A_LkEst3C_UQ
        ON dbo.TabCr1 (LkEst3A, LkEst3C)
        WHERE LkEst3A IS NOT NULL AND LkEst3C IS NOT NULL;
    PRINT 'Criado indice unico filtrado IX_TabCr1_LkEst3A_LkEst3C_UQ.';
END
GO

/* 6) Indice unico filtrado em TabCx1 para evitar credito duplicado do mesmo TabEst3C.
      Atenao: antes de criar, verifica se existem duplicidades legadas com LkControle > 0. */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE object_id = OBJECT_ID('dbo.TabCx1')
      AND name = 'IX_TabCx1_LkEst3A_LkControle_UQ'
)
BEGIN
    IF EXISTS (
        SELECT 1
        FROM dbo.TabCx1 WITH (NOLOCK)
        WHERE LkEst3A IS NOT NULL
          AND LkControle IS NOT NULL
          AND LkControle > 0
          AND OPERACAO = 'C'
        GROUP BY LkEst3A, LkControle
        HAVING COUNT(*) > 1
    )
    BEGIN
        PRINT 'AVISO: Existem registros legados duplicados em TabCx1 (LkEst3A, LkControle > 0, OPERACAO=C). Indice IX_TabCx1_LkEst3A_LkControle_UQ NAO foi criado automaticamente; higienize primeiro.';
    END
    ELSE
    BEGIN
        CREATE UNIQUE NONCLUSTERED INDEX IX_TabCx1_LkEst3A_LkControle_UQ
            ON dbo.TabCx1 (LkEst3A, LkControle)
            WHERE LkEst3A IS NOT NULL AND LkControle IS NOT NULL AND LkControle > 0 AND OPERACAO = 'C';
        PRINT 'Criado indice unico filtrado IX_TabCx1_LkEst3A_LkControle_UQ.';
    END
END
GO
