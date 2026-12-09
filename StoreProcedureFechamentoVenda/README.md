# Pacote: Stored Procedure de Finalizacao de Vendas — ServSic ERP

**Versao do pacote:** 1.0 (Rascunho / Prototipo para Base Isolada de Testes)  
**Compatibilidade SQL Server:** SQL Server 2008 R2 ou superior (`SET ANSI_NULLS ON`, `SET QUOTED_IDENTIFIER ON`, sem `CREATE OR ALTER`, sem `DROP IF EXISTS`, sem `THROW`, sem `FORMAT`, sem `TRY_CONVERT`, sem JSON nativo).  
**Aviso importante:** Execute **primeiro em uma copia isolada de testes** da base do cliente. Nao aplicar diretamente em producao sem rodar `00_Auditoria_PreCheck.sql` e a bateria de paridade `04_Testes_Base_Isolada.sql`.

---

## 1. Arquitetura (Motor Transacional + Facade)

Este pacote padroniza o fechamento de vendas do ServSic para ser reutilizado por:

- **Delphi (`SERV.exe`)** — via `TVendaFechamentoFacade` atras da feature flag `CFG_VENDA.UsaSpFinalizaVenda`
- **Worker / PIX** — substituindo o fechamento fragmentado sem transacao unica
- **Backend da API e Sistemas Web / Mobile** — executando a procedure com conta de menor privilegio (`rl_servsic_venda_api`)

A responsabilidade e dividida em duas camadas:

1. **Nucleo transacional no SQL Server (`dbo.sp_Venda_Finalizar`)**:
   - Abre transacao com `SET XACT_ABORT ON` e serializa o pedido via `sp_getapplock` (`@Resource = 'ServSicFechaPed_<Pedido>'`, `@LockOwner = 'Transaction'`).
   - Garante **idempotencia** (`TabEst3A.Venda = 1` + `Status = 'V'` + `FechamentoToken`).
   - Reconcilia cabecalho (`TabEst3A`), itens (`TabEst3B`) e pagamentos (`TabEst3C`).
   - Valida status permitido (`'V'`, `'A'`, conversao `'P' -> 'V'` com `@ConverterPreVenda = 1`, ou `'O' -> 'V'` com `@ConverterOrcamento = 1` e `CFG_VENDA.ConverteOrcamentoEmVendaCaixa = 'S'`), estoque insuficiente (`CFG_VENDA.BloqueiaTotalizacaoEstoqueInsuficiente`), cliente obrigatorio a prazo e caixa aberto (`CFG_CAIXA.AberturaFechamento` + `TabCx5`).
   - Calcula `PerComissao` e aplica reducao proporcional de comissao em `TabEst3B` quando ha desconto no pedido.
   - Baixa estoque via **`dbo.sp_Estoq_BaixaNew`** (que ja grava `TabEst1Mov` via `sp_Estoq_InsereMovNew`), atualiza `TabEst1.UltVenda` e `TabEst3B.QtdSaldo`/`DataInc`.
   - Lanca Contas a Receber (`TabCr1` quando `GeraConta = 1`, com `LkEst3C` protegido por indice unico filtrado) e historico a vista (`TabCr6` quando `GeraConta = 0` e `LkCliente > 0`).
   - Lanca Caixa (`TabCx1`, respeitando `CFG_CONTAS.R_VenEntrada` quando ha faturado + entrada) e atualiza saldo em `TabCx3` com `UPDLOCK`.
   - Atualiza `TabCli.UltVenda`, `TabCli02` (`Receber`, `SaldoLimite`, `UltimaCompra`) e `TabCli05` (cartao fidelidade quando `TabEst3A.LkFidelidade > 0`).
   - Marca `TabEst3A.Venda = 1`, `Status = 'V'`, `FechamentoToken`, `FechamentoInicio`, `LkTurno`, `DataTurno`, `LkCxFecha`.
   - Grava auditoria em `TabLog` (e `TabLogNew` se existir).

2. **Facade de Aplicacao (Delphi / API Web)** — fora da transacao SQL:
   - Autenticacao, autorizacao (`SERV.HabVenda`, empresa, caixa) e geracao do `IdempotencyKey` (UUID v4).
   - Coleta e persistencia de pagamentos em `TabEst3C` (Tela de Totalizacao multi-forma).
   - Operacoes externas apos o `COMMIT`: confirmacao/desfazimento TEF, PIX PSP, emissao fiscal NFC-e (`ServSic.DFe`), impressao de cupom/pedido/promissoria, abertura de gaveta, envio de SMS/WhatsApp e limpeza de `TabEst3Lock`.

---

## 2. Estrutura de Arquivos e Ordem de Execucao

1. `sql/00_Auditoria_PreCheck.sql` — Somente leitura. Verifica definicao real de `sp_Estoq_BaixaNew`, triggers em `TabEst3A`/`TabEst1`/`TabCx1`/`TabCr1`, PKs/`IDENTITY`, colunas aditivas e duplicidades historicas.
2. `sql/01_Schema_Aditivo_Fechamento.sql` — DDL 100% aditivo e idempotente (`FechamentoToken`, `FechamentoInicio`, `TabCr1.LkEst3C`, indices unicos filtrados em `TabCr1` e `TabCx1`, coluna `CFG_VENDA.UsaSpFinalizaVenda` com default `'N'`).
3. `sql/02_sp_Venda_Finalizar.sql` — Criacao/atualizacao da stored procedure `dbo.sp_Venda_Finalizar` (prototipo para base isolada).
4. `sql/03_Permissoes_Menor_Privilegio.sql` — Role `rl_servsic_venda_api` com `GRANT EXECUTE` restrito a SP (sem escrita direta nas tabelas financeiras/estoque).
5. `sql/04_Testes_Base_Isolada.sql` — Suite de testes ponta-a-ponta (8 cenarios + conferenia de paridade).
6. `sql/99_Rollback_Desativacao.sql` — Kill switch imediato (`UsaSpFinalizaVenda = 'N'`) e remocao opcional da SP sem afetar dados legados.
7. `docs/01_Contrato_SP_e_Integracao_API.md` — Assinatura, parametros, codigos de retorno, mapeamento HTTP, result set e exemplos T-SQL / Delphi / API.
8. `docs/02_Regras_Negocio_e_Mapeamento_Tabelas.md` — Mapeamento real das tabelas do ServSic e regras confirmadas no codigo Delphi.
9. `prompts/PROMPT_IA_Tela_Totalizacao_MultiForma.md` — Prompt pronto e autocontido para outra I.A. implementar a Tela de Totalizacao multi-forma integrando `dbo.sp_Venda_Finalizar`.

---

## 3. Convivencia com Versoes Legadas do `SERV.exe`

- O DDL de `01_Schema_Aditivo_Fechamento.sql` e **100% aditivo** (colunas `NULL` e indices unicos filtrados com `WHERE ... IS NOT NULL`), nao quebra nenhum `SERV.exe` antigo.
- A flag `CFG_VENDA.UsaSpFinalizaVenda` nasce em `'N'`.
- **Pre-requisito antes de habilitar fechamento via API em producao**:
  - Nao permita que terminais com `SERV.exe` antigo (que nao usam `sp_getapplock` nem transacao) fechem simultaneamente o mesmo pedido que a API; ou atualize os terminais para a versao com `TVendaFechamentoFacade`, ou restrinja a API a pedidos do proprio canal enquanto houver terminais legados ativos.
  - A SP tambem verifica `TabEst3Lock` (`Aberto = 1`) quando a tabela existir para reduzir risco de choque com terminal legado aberto na tela.
