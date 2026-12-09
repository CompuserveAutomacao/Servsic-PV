/* ============================================================================
   03_Permissoes_Menor_Privilegio.sql
   Compatibilidade: SQL Server 2008 R2+
   Objetivo: Conceder a conta da API/sistema externo apenas o minimo necessario
             para executar dbo.sp_Venda_Finalizar sem acesso de escrita direta
             nas tabelas financeiras/estoque (ownership chaining no schema dbo).

   IMPORTANTE:
     Ajuste o nome do usuario de banco (@ApiDbUser) conforme o ambiente.
     Para a Tela de Totalizacao (gravar TabEst3C / ler TabEst3A, TabEst3B,
     TabEst7, TabCli, TabCli02), recomenda-se encapsular tambem em SPs ou
     conceder permissoes estritamente limitadas a essas tabelas de staging.
   ============================================================================ */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

/* 1) Criar role dedicada para a API de fechamento */
IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = 'rl_servsic_venda_api' AND type = 'R')
BEGIN
    CREATE ROLE rl_servsic_venda_api;
    PRINT 'Role rl_servsic_venda_api criada.';
END
GO

/* 2) Conceder EXECUTE somente na SP de fechamento (e NovoPedido para abertura) */
GRANT EXECUTE ON dbo.sp_Venda_Finalizar TO rl_servsic_venda_api;
IF OBJECT_ID('dbo.NovoPedido', 'P') IS NOT NULL
    GRANT EXECUTE ON dbo.NovoPedido TO rl_servsic_venda_api;
GO

/* 3) Leituras minimas para tela de totalizacao/validacao de autorizacao */
GRANT SELECT ON dbo.SERV     TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabEst3A TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabEst3B TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabEst3C TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabEst7  TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabEst1  TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabCli   TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabCli02 TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabCx2   TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabCx3   TO rl_servsic_venda_api;
GRANT SELECT ON dbo.TabCx5   TO rl_servsic_venda_api;
GRANT SELECT ON dbo.CFG_VENDA TO rl_servsic_venda_api;
GRANT SELECT ON dbo.CFG_CAIXA TO rl_servsic_venda_api;

/* 4) Escrita estritamente no rascunho de pagamentos (TabEst3C) e cabecalho aberto (TabEst3A).
      NENHUMA permissao direta de INSERT/UPDATE/DELETE em:
      TabEst1, TabEst1Mov, TabCx1, TabCx3, TabCr1, TabCr6, TabCli02, TabLog.
      Essas tabelas so sao alteradas de forma atomica via dbo.sp_Venda_Finalizar. */
GRANT INSERT, UPDATE, DELETE ON dbo.TabEst3C TO rl_servsic_venda_api;
GRANT UPDATE ON dbo.TabEst3A TO rl_servsic_venda_api;
GO

/* 5) Exemplo de associacao de usuario SQL (descomentar e ajustar na base):
EXEC sp_addrolemember 'rl_servsic_venda_api', 'svc_servsic_api';
*/
PRINT 'Permissoes minimas aplicadas a role rl_servsic_venda_api.';
GO
