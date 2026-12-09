/* ============================================================================
   00_Auditoria_PreCheck.sql (SOMENTE LEITURA)
   Compatibilidade: SQL Server 2008 R2+
   Objetivo: Inspecionar a base alvo ANTES de instalar o schema aditivo e a
             dbo.sp_Venda_Finalizar. Nenhuma alteracao e realizada.
   ============================================================================ */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

PRINT '=== 1. INFORMACOES DO SERVIDOR E BANCO ===';
SELECT
    DB_NAME() AS BancoAtual,
    CAST(SERVERPROPERTY('ProductVersion') AS VARCHAR(50)) AS VersaoSQL,
    CAST(SERVERPROPERTY('Edition') AS VARCHAR(100)) AS EdicaoSQL,
    compatibility_level AS NivelCompatibilidade
FROM sys.databases
WHERE name = DB_NAME();

PRINT '=== 2. EMPRESA(S) E MULTI-EMPRESA ===';
IF OBJECT_ID('dbo.CFG_EMPRESA', 'U') IS NOT NULL
    SELECT TOP 5 NOME, RAZAOSOCIAL, CGC, ID_EMPRESA FROM dbo.CFG_EMPRESA WITH (NOLOCK);
ELSE
    PRINT 'AVISO: Tabela dbo.CFG_EMPRESA nao encontrada.';

IF OBJECT_ID('dbo.NFe_Emitente', 'U') IS NOT NULL
    SELECT COUNT(*) AS QtdEmitentesNFe FROM dbo.NFe_Emitente WITH (NOLOCK);

PRINT '=== 3. CHECAGEM DE PROCEDURES DEPENDENTES ===';
SELECT
    p.name AS ProcedureNome,
    CASE WHEN p.name <> RTRIM(p.name) THEN 'ALERTA: ESPACO NO NOME' ELSE 'OK' END AS StatusNome,
    p.create_date,
    p.modify_date,
    CASE WHEN OBJECT_DEFINITION(p.object_id) IS NULL THEN 'CRIPTOGRAFADA' ELSE 'LEGIVEL' END AS Definicao
FROM sys.procedures p
WHERE p.name LIKE 'sp_Estoq_%'
   OR p.name LIKE 'NewCod_TabCr%'
   OR p.name LIKE 'NewCod_TabCx%'
   OR p.name IN ('NovoPedido', 'sp_LimiteCliente', 'spRateioDescVenda', 'sp_Venda_Finalizar')
ORDER BY p.name;

PRINT '=== 4. DEFINICAO REAL DE sp_Estoq_BaixaNew (CONFERIR PARAMETROS E LOCKS) ===';
SELECT
    p.name AS ProcedureNome,
    OBJECT_DEFINITION(p.object_id) AS CodigoSQL
FROM sys.procedures p
WHERE RTRIM(p.name) IN ('sp_Estoq_BaixaNew', 'sp_Estoq_InsereMovNew', 'sp_LimiteCliente', 'NewCod_TabCr1', 'NewCod_TabCr6', 'NewCod_TabCx1');

PRINT '=== 5. TRIGGERS ATIVAS EM TABELAS DO FECHAMENTO ===';
SELECT
    OBJECT_NAME(t.parent_id) AS Tabela,
    t.name AS TriggerNome,
    CASE WHEN t.is_disabled = 1 THEN 'DESABILITADA' ELSE 'ATIVA' END AS Situacao,
    CASE
        WHEN t.name = 'Ven3a_RateioDescAcres' THEN 'ALERTA: TRIGGER ANTIGA FAZ SELECT E ASSUME 1 LINHA'
        ELSE 'OK/REVISAR'
    END AS Observacao
FROM sys.triggers t
WHERE OBJECT_NAME(t.parent_id) IN ('TabEst3A', 'TabEst3B', 'TabEst3C', 'TabEst1', 'TabEst1Mov', 'TabCx1', 'TabCx3', 'TabCr1', 'TabCr6', 'TabCli02', 'TabLog')
ORDER BY Tabela, TriggerNome;

PRINT '=== 6. COLUNAS CRITICAS E IDENTITY ===';
SELECT
    OBJECT_NAME(c.object_id) AS Tabela,
    c.name AS Coluna,
    TYPE_NAME(c.user_type_id) AS Tipo,
    c.max_length AS TamBytes,
    c.is_nullable AS AceitaNull,
    c.is_identity AS EhIdentity
FROM sys.columns c
WHERE (OBJECT_NAME(c.object_id) = 'TabEst3A' AND c.name IN ('Pedido', 'Controle', 'Venda', 'Status', 'Cancelada', 'idEmpresa', 'LkFidelidade', 'LkTurno', 'DataTurno', 'LkCxFecha', 'FechamentoToken', 'FechamentoInicio'))
   OR (OBJECT_NAME(c.object_id) = 'TabEst3C' AND c.name IN ('Controle', 'PEDIDO', 'VALOR', 'GERACONTA', 'LkCxFecha', 'idEmpresa'))
   OR (OBJECT_NAME(c.object_id) = 'TabCr1'   AND c.name IN ('Controle', 'LkEst3A', 'LkEst3C', 'LkCaixa', 'LkCxFecha', 'idEmpresa', 'Contrato'))
   OR (OBJECT_NAME(c.object_id) = 'TabCr6'   AND c.name IN ('Controle', 'LkEst3A', 'LkCaixa', 'idEmpresa'))
   OR (OBJECT_NAME(c.object_id) = 'TabCx1'   AND c.name IN ('Controle', 'LkEst3A', 'LkControle', 'LkCxFecha', 'NrAbertura', 'LkTipoLanca', 'DataTurno', 'LkTurno', 'SaldoAnterior', 'lkSaldoAnterior', 'idEmpresa'))
   OR (OBJECT_NAME(c.object_id) = 'CFG_VENDA' AND c.name IN ('BloqueiaTotalizacaoEstoqueInsuficiente', 'ConverteOrcamentoEmVendaCaixa', 'UsaSpFinalizaVenda'))
ORDER BY Tabela, Coluna;

PRINT '=== 7. DUPLICIDADES HISTORICAS EM TabEst3A(Pedido) ===';
SELECT
    COUNT(*) AS QtdPedidosRepetidosEmTabEst3A
FROM (
    SELECT Pedido
    FROM dbo.TabEst3A WITH (NOLOCK)
    WHERE Pedido IS NOT NULL
    GROUP BY Pedido
    HAVING COUNT(*) > 1
) d;

PRINT '=== 8. CONFERENCIA DE TABELAS AUXILIARES DE CONFIGURACAO E AUDITORIA ===';
SELECT
    v.Tabela,
    CASE WHEN OBJECT_ID('dbo.' + v.Tabela, 'U') IS NOT NULL THEN 'EXISTE' ELSE 'NAO EXISTE' END AS Situacao
FROM (
    SELECT 'CFG_VENDA' AS Tabela
    UNION ALL SELECT 'CFG_CAIXA'
    UNION ALL SELECT 'CFG_CONTAS'
    UNION ALL SELECT 'CFG_TURNO'
    UNION ALL SELECT 'CFG_PDV'
    UNION ALL SELECT 'CFG_CARTAOFIDELIDADE'
    UNION ALL SELECT 'TabCx5'
    UNION ALL SELECT 'TabCli05'
    UNION ALL SELECT 'TabEst3Lock'
    UNION ALL SELECT 'TabLog'
    UNION ALL SELECT 'TabLogNew'
) v;

PRINT '=== 9. CHECAGEM DE INDICES UNICOS ADITIVOS ===';
SELECT
    OBJECT_NAME(i.object_id) AS Tabela,
    i.name AS Indice,
    i.is_unique,
    i.filter_definition
FROM sys.indexes i
WHERE i.name IN ('IX_TabCr1_LkEst3A_LkEst3C_UQ', 'IX_TabCx1_LkEst3A_LkControle_UQ');

PRINT '=== PRE-CHECK FINALIZADO (SOMENTE LEITURA) ===';
GO
