# PROMPT PARA OUTRA I.A. — Tela de Totalizacao Multi-Forma de Pagamento e Finalizacao (ServSic ERP)

Copie e entregue o bloco abaixo integralmente para a I.A. que ira implementar a Tela de Totalizacao e o fluxo de finalizacao no sistema Web / API / Cliente.

---

## INICIO DO PROMPT

Voce vai implementar a **Tela de Totalizacao com Multi-Forma de Pagamento, Totalizacao e Finalizacao de Pedidos** integrada ao banco de dados do **ServSic ERP (SQL Server 2008 R2+)** e a stored procedure transacional **`dbo.sp_Venda_Finalizar`**.

Leia e siga **rigorosamente** todas as regras de negocio, tabelas reais, fluxo de persistencia e contrato da stored procedure abaixo. **Nao invente nomes de tabelas nem reimplemente a logica de baixa de estoque, caixa ou contas a receber fora da stored procedure.**

### 1. Principio Arquitetural Obrigatorio (Regra de Ouro)

- A Tela de Totalizacao / Backend da API e responsavel por:
  1. Carregar os dados do pedido (`TabEst3A`, `TabEst3B`, `TabEst3C`), cliente/limite (`TabCli`, `TabCli02`) e formas de pagamento (`TabEst7`).
  2. Permitir ao operador lancar **uma ou varias formas de pagamento combinadas** (ex.: Dinheiro + PIX + Cartao + Crediario parcelado), calcular restante, troco, gerar parcelas a prazo com vencimentos, validar regras de negocio e persistir os pagamentos em **`TabEst3C`** e os subtotais (`Entrada`, `Faturado`, `VLPAGO`) em **`TabEst3A`** mantendo `Venda = 0`.
  3. **No final do processo**, decidir se chama ou nao **`dbo.sp_Venda_Finalizar`**:
     - Se for **Orcamento (`Status = 'O'`) sem conversao** ou **Pre-Venda (`Status = 'P'`) sem conversao**: apenas salvar `TabEst3A`/`TabEst3C` e concluir a tela. **PROIBIDO chamar `dbo.sp_Venda_Finalizar`**.
     - Se for **Venda (`Status = 'V'` ou `'A'`)**: chamar `dbo.sp_Venda_Finalizar` com `@ConverterPreVenda = 0`.
     - Se for **Conversao de Pre-Venda em Venda (`Status = 'P'` -> `'V'`)**: chamar `dbo.sp_Venda_Finalizar` com `@ConverterPreVenda = 1`.
     - Se for **Conversao de Orcamento em Venda (`Status = 'O'` -> `'V'`)** e `CFG_VENDA.ConverteOrcamentoEmVendaCaixa = 'S'`: chamar `dbo.sp_Venda_Finalizar` com `@ConverterOrcamento = 1`.
- **PROIBIDO na aplicacao / API**:
  - Fazer `UPDATE TabEst1`, `INSERT TabEst1Mov`, `INSERT TabCx1`, `UPDATE TabCx3`, `INSERT TabCr1`, `INSERT TabCr6`, `UPDATE TabCli02` ou `UPDATE TabEst3A SET Venda = 1` diretamente. Tudo isso e feito atomicamente pela `dbo.sp_Venda_Finalizar`.
  - Usar recursos SQL posteriores ao SQL Server 2008 R2 (`OFFSET/FETCH`, `TRY_CONVERT`, `FORMAT`, `THROW`, `STRING_AGG`, `CREATE OR ALTER`, `DROP IF EXISTS`, funcoes JSON nativas).

### 2. Dados Carregados ao Abrir a Tela de Totalizacao

Dado um `Pedido` (`INT`) e o contexto autenticado (`idEmpresa`, `lkUsuario`, `lkCaixa`, `terminal`):

1. **Cabecalho (`TabEst3A`)**:
   - Ler `Pedido`, `Status`, `Venda`, `Cancelada`, `idEmpresa`, `LkCliente`, `Cliente`, `LkVendedor`, `TOTAL`, `DESCONTO`, `ACRESCIMO`, `VLPAGO`, `Entrada`, `Faturado`, `Contrato`, `VlBonus`, `LkFidelidade`.
   - Bloquear abertura se `Venda = 1 AND Status = 'V'` ("Este pedido ja foi finalizado.") ou `Cancelada = 1` / `Status = 'C'` ("Pedido cancelado.").
   - Conferir que existem itens em `TabEst3B` (`COUNT(*) > 0`) e que `VLPAGO >= 0`.
2. **Cliente e Limite (quando `LkCliente > 0`)**:
   - `TabCli`: `Controle`, `Nome`, `Bloqueado`, `LkTipoDoc`, `LkTipoDocConv`.
   - `TabCli02`: `Limite`, `Receber`, `SaldoLimite`, `TipoPrazo`, `DiaPagamento`.
3. **Formas de Pagamento (`TabEst7`)**:
   - Listar formas disponiveis: `Controle` (`LkTipo`), `Recebimento`, `GERACONTA` (`0` = A Vista / Caixa, `1` = A Prazo / CR), `CONTArec` (`Conta`), `AtivaTroco`, `Desbloqueado`.
   - Pre-selecionar forma preferencial do cliente (`TabCli.LkTipoDocConv` > `TabCli.LkTipoDoc` > forma padrao).
4. **Pagamentos ja lancados (`TabEst3C`)**:
   - Carregar linhas existentes `WHERE PEDIDO = @Pedido ORDER BY Controle`.
   - Calcular em tempo real:
     - `TotalPedido` = `ROUND(TabEst3A.VLPAGO, 2)`
     - `TotalLancado` = `SUM(TabEst3C.VALOR)`
     - `Restante` = `MAX(0, TotalPedido - TotalLancado)`
     - `VlAvista` = `SUM(TabEst3C.VALOR WHERE ISNULL(GERACONTA, 0) = 0)`
     - `VlPrazo` = `SUM(TabEst3C.VALOR WHERE ISNULL(GERACONTA, 0) = 1)`

### 3. Comportamento da Tela de Totalizacao Multi-Forma

1. **Multiplas formas no mesmo pedido**:
   - O operador escolhe uma forma de `TabEst7`, informa o valor (sugerido = `Restante`) e confirma.
   - Pode combinar livremente quantas formas precisar (ex.: R$ 50,00 em Dinheiro + R$ 100,00 em PIX + 3x de R$ 50,00 no Crediario).
   - Exibir lista clara dos pagamentos ja lancados, permitindo **excluir** qualquer linha antes da confirmacao final (e recalcular `TotalLancado`/`Restante` imediatamente).
2. **Troco (somente formas a vista com `GERACONTA = 0`)**:
   - Se `ValorInformado > Restante`:
     - Se a forma aceita troco (ex.: Dinheiro / `AtivaTroco` ou regra da forma), calcular `Troco = ValorInformado - Restante`.
     - Gravar em `TabEst3C.VALOR` o **valor liquido efetivo** (`Restante`, ou seja `ValorInformado - Troco`) e registrar `VLTROCO = Troco`.
     - Se a forma NAO aceita troco (ex.: Cartao/PIX/Crediario), impedir valor maior que `Restante`.
3. **Formas a Prazo (`TabEst7.GERACONTA = 1`)**:
   - **Validacao obrigatoria**: exigir `TabEst3A.LkCliente > 0` (se nao houver cliente, bloquear com mensagem clara: "Selecione um cliente para vendas a prazo.").
   - **Validacao de bloqueio e limite**: se `TabEst7.Desbloqueado <> 'S'`, validar cliente bloqueado e se `TabCli02.SaldoLimite >= (VlPrazoAtual + ValorNovoPrazo)` (exigindo autorizacao de supervisor se houver fluxo de liberacao, ou bloqueando).
   - **Geracao de 1 ou N parcelas**:
     - Permitir informar `QtdParcelas` (>= 1), data do 1o vencimento (ou regra de prazo do cliente `TabCli02.TipoPrazo` / `DiaPagamento`, padrao +30 dias por parcela) e `NumDoc` (padrao = numero do pedido).
     - Dividir o valor a prazo em `N` parcelas garantindo que a **soma exata dos centavos** feche com o total a prazo (ajuste de diferenca de centavos na 1a ou ultima parcela, nunca perdendo 0,01).
     - Permitir editar vencimento e valor de cada parcela antes de confirmar (revalidando soma) e, se for cheque, informar `Banco`, `Agencia`, `ContaBan`, `N_Cheque`, `Emitente`, `ObsCheq`.
     - Persistir **1 linha em `TabEst3C` por parcela**, todas com `GERACONTA = 1`, `VENCIMENTO` preenchido e `PARCELA` sequencial (`1, 2, ..., N`).
4. **Persistencia de cada linha em `TabEst3C` e atualizacao de `TabEst3A`**:
   - Resolver `LkConta` em `TabCx2` a partir de `TabEst7.CONTArec` (`WHERE CODIGO = TabEst7.CONTArec`).
   - Gravar em `TabEst3C`: `PEDIDO`, `LKTIPO`, `RECEBIMENTO`, `GERACONTA`, `VALOR`, `TOTAL`, `DIVIDA`, `VlFatura`, `VENCIMENTO`, `PARCELA`, `NUMDOC`, `CONTA`, `LkConta`, `LKCAIXA`, `CAIXA`, `LKOPERADOR`, `OPERADOR`, `DATA`, `HORA`, `ATIVATROCO`, `VLTROCO`, `idEmpresa`, dados de cheque.
   - Atualizar `TabEst3A`: `VLPAGO = ROUND(VLPAGO, 2)`, `Entrada = VlAvista`, `Faturado = VlPrazo` (mantendo `Venda = 0`).
   - **Atencao**: verifique no banco se `TabEst3C.Controle` e `IDENTITY` ou se deve ser gerado via `spTabEst3c` / `MAX+1` protegido; nao fixe valor manual se a coluna for `IDENTITY`.

### 4. Finalizacao — Chamada a `dbo.sp_Venda_Finalizar`

Quando `Restante <= 0.01` e o usuario clicar em **Confirmar / Finalizar**:

1. **Caso Orcamento (`Status = 'O'`) sem conversao ou Pre-Venda (`Status = 'P'`) sem conversao**:
   - Confirmar gravacao em `TabEst3A` e `TabEst3C` e encerrar com sucesso ("Orcamento/Pre-venda salvo com sucesso."). **NAO chamar `dbo.sp_Venda_Finalizar`**.
2. **Caso Venda (`Status = 'V'` ou `'A'`) OU Conversao de Pre-Venda em Venda (`Status = 'P'` -> `'V'`)**:
   - Gerar **uma unica vez por clique de confirmacao** um UUID v4 (`idempotencyKey`) e guarda-lo no estado da tela/requisicao (se der timeout de rede e o operador clicar em tentar novamente, **reusar o mesmo `idempotencyKey`**!).
   - Desabilitar botao de confirmar durante a execucao (evitar duplo clique).
   - Chamar o backend/SP:
     ```sql
     EXEC dbo.sp_Venda_Finalizar
         @Pedido             = @Pedido,
         @IdEmpresa          = @IdEmpresaDoToken,
         @LkUsuario          = @LkUsuarioDoToken,
         @LkCaixa            = @LkCaixaDaSessao,
         @Terminal           = @TerminalOrigem,
         @ConverterPreVenda  = @BitConverterPreVenda,   -- 1 se P->V, 0 se V
         @ConverterOrcamento = @BitConverterOrcamento,  -- 1 se O->V, 0 caso contrario
         @IdempotencyKey     = @IdempotencyKey,
         @CodigoResultado    = @CodigoResultado OUTPUT,
         @Mensagem           = @Mensagem OUTPUT;
     ```
   - **Tratamento dos retornos**:
     - `OK_FINALIZADA` ou `OK_JA_FINALIZADA`: exibir tela de confirmacao com resumo (`Pedido`, `VlPago`, `Entrada`, `Faturado`, `Troco`) e disparar acoes pos-commit (impressao de comprovante/pedido, emissao NFC-e, envio WhatsApp se solicitado).
     - `FECHAMENTO_EM_ANDAMENTO`: avisar que o pedido esta sendo processado e oferecer retry com o **mesmo `idempotencyKey`**.
     - `CAIXA_FECHADO`, `ESTOQUE_INSUFICIENTE`, `CLIENTE_OBRIGATORIO_PRAZO`, `PAGAMENTO_INSUFICIENTE`, `PEDIDO_CANCELADO`, `STATUS_NAO_PERMITE`, `PEDIDO_PARCIAL_LEGADO`, `ERR_NAO_ENCONTRADO`: exibir a `@Mensagem` em linguagem de negocio clara (nunca mostrar nomes de tabelas SQL ou stack trace na UI) e manter a tela pronta para correcao.

### 5. Requisitos de UX e Qualidade

- Navegacao 100% operacional por teclado (`Enter` adiciona/confirma, `Esc` cancela/volta, atalhos visiveis para adicionar forma, gerar parcelas e finalizar).
- Valores monetarios sempre com precisao decimal (`DECIMAL(18,2)` / centavos inteiros no frontend), nunca arredondamento impreciso de ponto flutuante.
- Mensagens curtas, humanas e em portugues do Brasil, sem jargao tecnico de banco de dados.
- Entregar tambem testes automatizados cobrindo:
  1. Venda `'V'` paga com 1 forma a vista + troco.
  2. Venda `'V'` multi-forma (entrada dinheiro/PIX + 3 parcelas a prazo em `TabEst3C`) -> chama SP com `@ConverterPreVenda = 0`.
  3. Conversao de Pre-Venda `'P'` -> `'V'` no Caixa -> chama SP com `@ConverterPreVenda = 1`.
  4. Gravacao de Pre-Venda `'P'` (sem converter) e Orcamento `'O'` -> grava `TabEst3C` e **NAO** chama SP.
  5. Retry apos timeout usando o mesmo `IdempotencyKey` -> recebe `OK_JA_FINALIZADA` sem duplicar pagamentos nem estoque.

## FIM DO PROMPT
