# 01 — Contrato da Stored Procedure `dbo.sp_Venda_Finalizar` e Integracao API

## 1. Visao Geral

A stored procedure `dbo.sp_Venda_Finalizar` e a **porta unica transacional e idempotente** para finalizar uma venda (ou converter uma pre-venda `'P'` / orcamento `'O'` em venda `'V'`) no banco SQL Server do ServSic.

Ela pressupoe que o pedido (`TabEst3A`), os itens (`TabEst3B`) e as formas de pagamento (`TabEst3C`) **ja foram persistidos** previamente pela tela de venda / tela de totalizacao.

---

## 2. Assinatura T-SQL

```sql
dbo.sp_Venda_Finalizar
    @Pedido              INT,                   -- Obrigatorio: numero do pedido (TabEst3A.Pedido)
    @IdEmpresa           INT          = NULL,   -- Recomendado: empresa do token/sessao (obrigatorio se multi-empresa)
    @LkUsuario           INT,                   -- Obrigatorio: usuario autenticado (SERV.Controle)
    @LkCaixa             INT          = NULL,   -- Caixa da operacao (TabCx3.Controle). Fallback: TabEst3C.LkCaixa -> 1
    @Terminal            VARCHAR(30)  = 'API',  -- Identificacao da origem (ex: 'API:WEB', 'DELPHI:CAIXA01')
    @ConverterPreVenda   BIT          = 0,      -- 1 = autoriza converter Status 'P' -> 'V'
    @ConverterOrcamento  BIT          = 0,      -- 1 = autoriza converter Status 'O' -> 'V' (se CFG_VENDA permitir)
    @IdempotencyKey      VARCHAR(36)  = NULL,   -- UUID v4 gerado pela aplicacao para retry seguro apos timeout
    @CodigoResultado     VARCHAR(30)  OUTPUT,   -- Codigo canonico do resultado
    @Mensagem            VARCHAR(250) OUTPUT    -- Mensagem curta em linguagem de negocio
```

---

## 3. Codigos de Retorno e Mapeamento HTTP (API)

| `@CodigoResultado` | Return Code | HTTP Sugerido | Significado | Acao no Cliente / API |
|---|---:|---:|---|---|
| `OK_FINALIZADA` | `0` | `200 OK` | Venda finalizada nesta chamada | Prosseguir com pos-commit (NFC-e, comprovante, TEF confirm) |
| `OK_JA_FINALIZADA` | `0` | `200 OK` | Pedido ja estava com `Venda=1` e `Status='V'` | Tratar como sucesso idempotente; nao relancar nada |
| `ERR_NAO_ENCONTRADO` | `1` / `3` | `404 Not Found` | Pedido invalido ou nao existe na empresa | Informar pedido nao encontrado |
| `AMBIGUOUS_PEDIDO` | `4` | `409 Conflict` | Mais de 1 linha em `TabEst3A` com mesmo `Pedido` | Exigir `@IdEmpresa` explicito |
| `PEDIDO_CANCELADO` | `5` | `409 Conflict` | Pedido cancelado (`Cancelada=1` ou `Status='C'`) | Bloquear fechamento |
| `STATUS_NAO_PERMITE` | `6` | `422 Unprocessable` | Status `'O'` sem permissao ou `'P'` com `@ConverterPreVenda=0` | Informar que pedido e orcamento/pre-venda |
| `SEM_ITENS` | `7` | `422 Unprocessable` | Nenhum item em `TabEst3B` | Bloquear fechamento |
| `TOTAL_INVALIDO` | `8` | `422 Unprocessable` | Total ou `VlPago` negativo | Revisar pedido |
| `PAGAMENTO_INSUFICIENTE` | `9` | `422 Unprocessable` | Sem linhas em `TabEst3C` ou `SUM(Valor) + 0.01 < VlPago` | Voltar para tela de totalizacao |
| `CLIENTE_OBRIGATORIO_PRAZO` | `10` | `422 Unprocessable` | Existe pagamento `GeraConta=1` com `LkCliente <= 0` | Exigir selecao de cliente |
| `ESTOQUE_INSUFICIENTE` | `11` | `422 Unprocessable` | `CFG_VENDA.BloqueiaTotalizacaoEstoqueInsuficiente='S'` e falta saldo | Mostrar produtos sem estoque |
| `CAIXA_FECHADO` | `12` | `409 Conflict` | `CFG_CAIXA.AberturaFechamento='S'` e sem `TabCx5` aberto | Solicitar abertura de caixa |
| `FECHAMENTO_EM_ANDAMENTO` | `2` | `409 / 503` | Timeout no `sp_getapplock` (outro processo fechando) | Aguardar e tentar novamente com mesmo `IdempotencyKey` |
| `PEDIDO_PARCIAL_LEGADO` | `13` | `409 Conflict` | `Venda=0`, mas ja ha mov. estoque/caixa/CR de crash legado | Encaminhar para conferencia; nunca duplicar |
| `ERR_SQL_EXCECAO` | `-1` | `500 Internal Error` | Excecao SQL capturada (transacao revertida) | Logar erro tecnico e exibir mensagem amigavel |

---

## 4. Result Set Retornado

Em caso de sucesso (`OK_FINALIZADA` ou `OK_JA_FINALIZADA`), a SP retorna um unico result set:

- `CodigoResultado` (`VARCHAR(30)`)
- `Mensagem` (`VARCHAR(250)`)
- `JaFinalizada` (`INT`: `0` ou `1`)
- `Pedido` (`INT`)
- `Status` (`VARCHAR(5)` — `'V'`)
- `Venda` (`BIT` — `1`)
- `VlPago` (`FLOAT`)
- `Entrada` (`DECIMAL(18,2)`) — em `OK_FINALIZADA`
- `Faturado` (`DECIMAL(18,2)`) — em `OK_FINALIZADA`
- `QtdItensBaixados` (`INT`) — em `OK_FINALIZADA`
- `QtdTitulosCr1` (`INT`) — em `OK_FINALIZADA`
- `QtdTitulosCr6` (`INT`) — em `OK_FINALIZADA`
- `QtdLancCaixa` (`INT`) — em `OK_FINALIZADA`
- `FechamentoToken` (`VARCHAR(36)`)

---

## 5. Exemplo de Chamada T-SQL

```sql
DECLARE
    @Codigo   VARCHAR(30),
    @Mensagem VARCHAR(250),
    @Token    VARCHAR(36);

SET @Token = CONVERT(VARCHAR(36), NEWID());

EXEC dbo.sp_Venda_Finalizar
    @Pedido             = 123456,
    @IdEmpresa          = 1,
    @LkUsuario          = 10,
    @LkCaixa            = 2,
    @Terminal           = 'API:PDV-WEB',
    @ConverterPreVenda  = 0,
    @ConverterOrcamento = 0,
    @IdempotencyKey     = @Token,
    @CodigoResultado    = @Codigo   OUTPUT,
    @Mensagem           = @Mensagem OUTPUT;

SELECT @Codigo AS CodigoResultado, @Mensagem AS Mensagem;
```

---

## 6. Exemplo de Endpoint REST na API (Facade)

### Requisicao

```http
POST /api/v1/vendas/123456/finalizar
Authorization: Bearer <JWT_COM_ID_EMPRESA_E_LK_USUARIO>
Idempotency-Key: 9b2d0b9e-4c6f-4d19-9a88-1f2e3a4b5c6d
Content-Type: application/json

{
  "converterPreVenda": false,
  "converterOrcamento": false,
  "lkCaixa": 2
}
```

- **Regra de seguranca da API**:
  - `idEmpresa` e `lkUsuario` devem vir **sempre do JWT autenticado**, nunca confiando no body.
  - Verificar permissao em `SERV` (`HabVenda = 1`, e permissao de caixa quando `converterPreVenda = true`).
  - Em caso de timeout HTTP/rede, o frontend deve reenviar exatamente com o mesmo header `Idempotency-Key`.

### Resposta (200 OK)

```json
{
  "codigoResultado": "OK_FINALIZADA",
  "mensagem": "Venda finalizada com sucesso.",
  "jaFinalizada": false,
  "pedido": 123456,
  "status": "V",
  "venda": true,
  "vlPago": 250.00,
  "entrada": 100.00,
  "faturado": 150.00,
  "qtdItensBaixados": 3,
  "qtdTitulosCr1": 2,
  "qtdTitulosCr6": 1,
  "qtdLancCaixa": 1,
  "fechamentoToken": "9b2d0b9e-4c6f-4d19-9a88-1f2e3a4b5c6d"
}
```
