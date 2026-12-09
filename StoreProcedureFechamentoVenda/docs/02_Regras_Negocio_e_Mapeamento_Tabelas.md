# 02 — Regras de Negocio e Mapeamento Real de Tabelas (ServSic ERP)

Este documento resume as tabelas e regras confirmadas no codigo-fonte do ServSic (`Ven2006.pas`, `Ven2006Total.pas`, `SvDmVen.pas`, `SvDmFin.pas`, `ServPsqVendaSql.pas`, `SvDmDados.pas`, `Scripts/BaixaEstoque/2 spEstoq_BaixaNew.sql`).

---

## 1. Mapa de Tabelas Reais

Nunca usar nomes genericos (`PEDIDO`, `VENDA`, `ESTOQUE`). Os nomes reais no SQL Server do ServSic sao:

- **`TabEst3A`**: Cabecalho do pedido/venda.
  - Chave operacional: `Pedido` (combinar com `ISNULL(idEmpresa, 1)` quando multi-empresa).
  - Estado: `Status` (`'V'` venda, `'A'` alteracao, `'P'` pre-venda, `'O'` orcamento, `'C'` cancelada), `Venda` (`BIT`: `0` aberto, `1` finalizado), `Cancelada` (`BIT`).
  - **Regra critica**: `Status = 'V'` sozinho NAO significa venda fechada! Um pedido em digitacao nasce com `Status = 'V'` e `Venda = 0`. O marcador confiavel de fechamento e `Venda = 1 AND Status = 'V' AND ISNULL(Cancelada, 0) = 0`.
  - Valores: `TOTAL` (soma bruta dos itens), `DESCONTO`, `ACRESCIMO`, `VLPAGO` (`(TOTAL + ACRESCIMO) - DESCONTO`), `Entrada` (soma `TabEst3C` com `GeraConta = 0`), `Faturado` (soma `TabEst3C` com `GeraConta = 1`), `QtdItens`.
  - Vinculos: `LkCliente`, `Cliente`, `LkVendedor`, `Vendedor`, `LkCxFecha`, `LkTurno`, `DataTurno`, `Contrato`, `VlBonus`, `LkFidelidade`, `idEmpresa`.
  - Campos aditivos de controle: `FechamentoToken` (`VARCHAR(36)`), `FechamentoInicio` (`DATETIME`).

- **`TabEst3B`**: Itens do pedido.
  - Ligacao: `PEDIDO` = `TabEst3A.Pedido`.
  - Principais campos: `Controle`, `LkProduto` (`TabEst1.Controle`), `CodInterno`, `Produto`, `Quantidade`, `VlUnitario`, `Total`, `Desconto`, `Comissao`, `LkBaixa` (`0` = loja `Quantidade`; `1` = deposito `QtdDepos`), `lkVarejo_Atacado` (`0` = unitario; `1` = `Quantidade * TabEst1.QtdAtacado`), `DataInc`, `QtdSaldo`.

- **`TabEst3C`**: Formas de pagamento / parcelas lancadas na Totalizacao.
  - Ligacao: `PEDIDO` = `TabEst3A.Pedido`.
  - Principais campos: `Controle`, `PEDIDO`, `LKTIPO` (`TabEst7.Controle`), `RECEBIMENTO`, `GERACONTA` (`BIT`: `0` = a vista/caixa; `1` = a prazo/CR), `VALOR` (valor liquido efetivo da parcela/forma, ja descontado troco), `TOTAL`, `DIVIDA`, `VlFatura`, `VENCIMENTO`, `PARCELA` (int sequencial), `NUMDOC`, `CONTA` (codigo da conta em `TabCx2`), `LkConta` (`TabCx2.Controle`), `LKCAIXA`, `CAIXA`, `LKOPERADOR`, `OPERADOR`, `DATA`, `HORA`, `ATIVATROCO`, `VLTROCO`, `LkCxFecha`, `idEmpresa`, e campos de cheque (`Banco`, `Agencia`, `ContaBan`, `N_Cheque`, `Emitente`, `ObsCheq`).

- **`TabEst7`**: Cadastro de Formas de Pagamento.
  - Principais campos: `Controle`, `Recebimento` (descricao), `GERACONTA` (`BIT`: `1` gera titulo em `TabCr1`; `0` entra no caixa `TabCx1`), `CONTArec` (codigo da conta para `TabEst3C.Conta`), `AtivaTroco` (`INT`: `1` aceita troco), `Desbloqueado` (`'S'` libera venda a prazo mesmo se cliente bloqueado), `IntegraTp` (TEF).

- **`TabEst1` e `TabEst1Mov`**: Produtos e movimentacao fisica de estoque.
  - Baixa SEMPRE via `dbo.sp_Estoq_BaixaNew` (`@Operacao = 1`, `@LkTipoMov = 1`).
  - Produtos com `TabEst1.NaoSaiTabela = 1` sao servicos e **NAO** sofrem baixa nem geram `TabEst1Mov`.
  - `sp_Estoq_BaixaNew` ja chama `sp_Estoq_InsereMovNew` internamente (nunca chamar as duas juntas para evitar duplicidade em `TabEst1Mov`).

- **`TabCr1` e `TabCr6`**: Contas a Receber.
  - `TabCr1`: titulos a prazo (`GeraConta = 1` e `LkCliente > 0`). Vinculados via `LkEst3A = Pedido` e `LkEst3C = TabEst3C.Controle` (com indice unico filtrado `IX_TabCr1_LkEst3A_LkEst3C_UQ`). `PARCELA` formatada `'01/NN'..'NN/NN'`.
  - `TabCr6`: historico de compras a vista do cliente (`GeraConta = 0` e `LkCliente > 0`, gravado ja quitado com `TotalPago = Valor` e `DataQuita = hoje`).

- **`TabCx1`, `TabCx2`, `TabCx3`, `TabCx5`**: Caixa.
  - `TabCx1`: lancamentos do caixa (`Operacao = 'C'`, `LkTipoLanca = 1`, `LkEst3A = Pedido`, `LkControle = TabEst3C.Controle`).
  - `TabCx2`: plano de contas (`Codigo` -> `Controle`).
  - `TabCx3`: cadastro e saldo corrente de cada caixa (`SALDO`, `SaldoAnterior`, `LkCx1`) — atualizado atomicamente junto com `TabCx1`.
  - `TabCx5`: controle de aberturas/fechamentos de caixa (`Fechado <> 1` e `Fecha <> 'S'`). Fornece `LkCxFecha = TabCx5.Controle` e `NrAbertura = TabCx5.NrAbertura`.

- **`TabCli`, `TabCli02`, `TabCli05`**: Cliente, Limite e Fidelidade.
  - `TabCli.UltVenda`: atualizado para a data da venda quando `LkCliente > 0`.
  - `TabCli02`: `RECEBER += Faturado`, `SALDOLIMITE -= Faturado`, `ULTIMACOMPRA = hoje` quando `LkCliente > 0 AND Faturado > 0`.
  - `TabCli05`: bonus de cartao fidelidade quando `CFG_PDV.CARTAOFIDELIDADE = 'S'`, `CFG_CARTAOFIDELIDADE.BonusVenda = 'S'`, `VlBonus > 0` e `TabEst3A.LkFidelidade > 0`.

- **`TabLog` e `TabLogNew`**: Auditoria operacional de fechamento.

---

## 2. Configuracoes em Banco (`CFG_*` — equivalentes a `LerIni`)

| Tabela | Coluna | Efeito no Fechamento |
|---|---|---|
| `CFG_VENDA` | `BloqueiaTotalizacaoEstoqueInsuficiente` | Se `'S'`, impede finalizar quando algum item fisico nao tem saldo suficiente |
| `CFG_VENDA` | `ConverteOrcamentoEmVendaCaixa` | Se `'S'`, permite converter `'O' -> 'V'` quando `@ConverterOrcamento = 1` |
| `CFG_VENDA` | `UsaSpFinalizaVenda` | Feature flag (`'S'`/`'N'`) para ativar a SP no Delphi com kill switch instantaneo |
| `CFG_CAIXA` | `AberturaFechamento` | Se `'S'`, exige registro aberto em `TabCx5` para o `@LkCaixa` quando ha recebimento a vista |
| `CFG_CONTAS` | `R_VenEntrada` | Se preenchida e `Faturado > 0`, substitui `TabEst3C.Conta` na entrada lancada em `TabCx1` |
| `CFG_TURNO` | `DATATURNO`, `NTURNO` | Gravados em `TabCx1.DATATURNO` e `TabCx1.LKTURNO` |
| `CFG_PDV` | `CARTAOFIDELIDADE` | Habilita regra de bonus em `TabCli05` |
| `CFG_CARTAOFIDELIDADE` | `BonusVenda` | Se `'S'`, acumula `TabEst3A.VlBonus` em `TabCli05` |

---

## 3. Regra de Decisao por Status

- **`Status = 'O'` (Orcamento)** sem conversao: gravar `TabEst3A`/`B`/`C` e **NAO** chamar `dbo.sp_Venda_Finalizar`.
- **`Status = 'P'` (Pre-Venda)** sem conversao: gravar `TabEst3A`/`B`/`C` e **NAO** chamar `dbo.sp_Venda_Finalizar` (nao baixa estoque nem lanca caixa/CR).
- **`Status = 'V'` ou `'A'` (Venda)**: gravar `TabEst3A`/`B`/`C` e **chamar `dbo.sp_Venda_Finalizar` com `@ConverterPreVenda = 0`**.
- **`Status = 'P'` (Conversao de Pre-Venda em Venda no Caixa)**: gravar/confirmar `TabEst3C` + `TabEst3A` e **chamar `dbo.sp_Venda_Finalizar` com `@ConverterPreVenda = 1`**.
- **`Status = 'O'` (Conversao de Orcamento em Venda no Caixa, somente se `CFG_VENDA.ConverteOrcamentoEmVendaCaixa = 'S'`)**: chamar `dbo.sp_Venda_Finalizar` com `@ConverterOrcamento = 1`.
