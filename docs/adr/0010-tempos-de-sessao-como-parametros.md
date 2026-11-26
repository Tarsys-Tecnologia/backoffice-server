# ADR-0010: Tempos de sessão e regras de segurança como parâmetros, sem mexer no código

## Status
Aceita

## Data
2026-11-26

## Contexto
O turno de um colaborador pode durar 12 horas, enquanto uma sessão de administrador deve expirar mais cedo. Esses tempos vão ser ajustados com o uso, e algumas empresas vão pedir valores diferentes. Mudar isso não pode exigir deploy ([visão §7.5 e §8.2](../produto/visao-e-arquitetura.md)).

## Decisão
- Tempos de token e de sessão, bloqueio, validade de código, convite e senha provisória, tamanho mínimo da senha e duração do modo suporte são parâmetros `auth.*` (`ParametroDefinicao` do próprio Backoffice). **[Lucas, 26/11]**
- Cada parâmetro tem padrão no nível Sistema e faixa de mínimo e máximo. A sobrescrita por empresa é feita **só pelo staff**, e valor fora da faixa é recusado. **[Proposta]**
- Padrões **[Lucas, 26/11]**: token 10 min; colaborador com máximo de 12 h e ocioso de 120 min; código de e-mail 10 min; bloqueio após 5 tentativas por 15 min; convite e senha provisória de 72 h; senha com mínimo de 8; suporte de 60 min. A sessão privilegiada (máximo de 12 h, ocioso de 30 min) e as faixas são **[Proposta]**. A tabela completa está na visão §7.5.
- "Ocioso" é o tempo sem renovar o token: o refresh token tem validade deslizante igual ao ocioso e validade absoluta igual ao máximo. **[Proposta]**
- Regra para os fronts: só renovar o token quando houve ação da pessoa desde a última renovação. **[Proposta]**
- Detalhes de implementação no OpenIddict (claim de início de sessão, validade por principal). **[Builder]**

## Alternativas consideradas
- **Constantes no código:** cada ajuste exige deploy.
- **`appsettings`:** exige deploy por ambiente e não permite valor por empresa (viola Art. IV).

## Consequências
- (+) Ajustar tempos ou atender uma empresa específica é cadastro, não código.
- (−) O emissor de tokens precisa resolver parâmetros por empresa e por cargo a cada emissão, e todo parâmetro novo precisa de teste "empresa sem valor mantém o comportamento".

## Artigos da constituição relacionados
Art. IV, XI
