/* ============================================================================
   99_Rollback_Desativacao.sql
   Compatibilidade: SQL Server 2008 R2+
   Objetivo: Desativar imediatamente o novo motor (kill switch) e, se
             desejado, remover a procedure sem impactar dados legados.
   ============================================================================ */
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;

/* 1) KILL SWITCH IMEDIATO (sem derrubar conexoes nem perder auditoria) */
IF OBJECT_ID('dbo.CFG_VENDA', 'U') IS NOT NULL
   AND COL_LENGTH('dbo.CFG_VENDA', 'UsaSpFinalizaVenda') IS NOT NULL
BEGIN
    UPDATE dbo.CFG_VENDA SET UsaSpFinalizaVenda = 'N';
    PRINT 'Feature flag CFG_VENDA.UsaSpFinalizaVenda revertida para N.';
END
GO

/* 2) OPCIONAL: Remover a procedure (descomentar somente se quiser desinstalar)
IF OBJECT_ID('dbo.sp_Venda_Finalizar', 'P') IS NOT NULL
BEGIN
    DROP PROCEDURE dbo.sp_Venda_Finalizar;
    PRINT 'Procedure dbo.sp_Venda_Finalizar removida.';
END
*/

/* 3) NAO e necessario remover as colunas aditivas (FechamentoToken,
      FechamentoInicio, TabCr1.LkEst3C) nem os indices unicos filtrados:
      eles sao 100% compativeis com o SERV.exe legado e preservam a trilha
      de auditoria das vendas ja fechadas pelo novo motor. */
GO
