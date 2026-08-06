# Requirements Document

## Introduction

Sistema monolítico de controle de produtos desenvolvido em ASP.NET Core .NET 8, hospedado no AWS Elastic Beanstalk com Docker. A aplicação integra páginas web (MVC/Razor), autenticação baseada em cookies, painel administrativo, regras de negócio em camadas de serviço, API interna REST, acesso direto ao DynamoDB, envio de imagens para Amazon S3, logs estruturados para CloudWatch e arquivos para implantação Docker no Elastic Beanstalk.

Restrições arquiteturais: NÃO utilizar Lambda, API Gateway, ECS ou banco de dados relacional.

## Glossary

- **Sistema**: A aplicação Product Manager AWS como um todo
- **Módulo_Autenticação**: Componente responsável por login, logout, gerenciamento de sessão e proteção contra ataques
- **Módulo_Produtos**: Componente responsável pelo CRUD completo de produtos
- **Módulo_Estoque**: Componente responsável por movimentações e controle de estoque
- **Módulo_Imagens**: Componente responsável pelo upload, armazenamento e exibição de imagens no S3
- **Módulo_Admin**: Componente responsável pela gestão de usuários e auditoria
- **Módulo_Dashboard**: Componente responsável pela exibição de indicadores e estatísticas
- **Módulo_API**: Componente responsável pelos endpoints REST internos
- **Módulo_HealthCheck**: Componente responsável por verificações de saúde da aplicação
- **Módulo_Logs**: Componente responsável pelo logging estruturado para CloudWatch
- **Módulo_Erros**: Componente responsável pelo tratamento global de erros
- **Admin**: Usuário com perfil administrativo com acesso completo ao sistema
- **Viewer**: Usuário com perfil de visualização, com acesso restrito a consultas
- **SKU**: Stock Keeping Unit, identificador único de um produto
- **Movimentação**: Registro de entrada, saída ou ajuste de estoque
- **Auditoria**: Registro de todas as ações realizadas no sistema com valores anteriores e novos
- **URL_Pré_Assinada**: URL temporária gerada pelo S3 para acesso a objetos em buckets privados
- **Data_Protection**: Mecanismo do ASP.NET Core para proteção de dados sensíveis e cookies
- **ALB**: Application Load Balancer da AWS

## Requirements

### Requisito 1: Autenticação por Credenciais

**User Story:** Como um usuário, eu quero fazer login com e-mail e senha, para que eu possa acessar o sistema de forma segura.

#### Critérios de Aceitação

1. WHEN um usuário submete credenciais válidas (e-mail e senha), THE Módulo_Autenticação SHALL autenticar o usuário, resetar o contador de tentativas falhas para zero e emitir um cookie de sessão com os atributos HttpOnly, Secure e SameSite=Strict.
2. WHEN um usuário submete credenciais inválidas, THE Módulo_Autenticação SHALL rejeitar a tentativa e exibir mensagem genérica de erro sem revelar qual campo está incorreto nem se a conta existe ou está bloqueada.
3. WHEN um usuário submete credenciais inválidas pela quinta vez consecutiva para o mesmo e-mail, THE Módulo_Autenticação SHALL bloquear a conta e rejeitar tentativas subsequentes com a mesma mensagem genérica de erro do critério 2 até que um Admin desbloqueie a conta.
4. THE Módulo_Autenticação SHALL utilizar o PasswordHasher do ASP.NET Core para armazenar e verificar senhas.
5. THE Módulo_Autenticação SHALL incluir token anti-CSRF em todos os formulários e validar o token em cada requisição POST, PUT e DELETE.
6. IF uma requisição POST, PUT ou DELETE é recebida com token anti-CSRF ausente ou inválido, THEN THE Módulo_Autenticação SHALL rejeitar a requisição com erro de acesso negado e não processar a operação solicitada.
7. WHEN uma sessão permanece inativa por mais de 30 minutos, THE Módulo_Autenticação SHALL expirar a sessão e redirecionar o usuário para a página de login.
8. WHEN uma sessão atinge 8 horas de duração total independentemente de atividade, THE Módulo_Autenticação SHALL expirar a sessão e redirecionar o usuário para a página de login.

### Requisito 2: Perfis de Acesso

**User Story:** Como um administrador, eu quero controlar os níveis de acesso dos usuários, para que cada um veja apenas o que lhe é permitido.

#### Critérios de Aceitação

1. THE Módulo_Autenticação SHALL reconhecer exatamente dois perfis de acesso: Admin e Viewer, sendo que cada usuário autenticado possui um único perfil atribuído.
2. WHILE um usuário está autenticado com perfil Viewer, THE Sistema SHALL restringir o acesso apenas a funcionalidades de consulta (dashboard, listagem e detalhes de produtos), bloqueando operações de criação, edição e remoção de dados.
3. WHILE um usuário está autenticado com perfil Admin, THE Sistema SHALL conceder acesso a todas as funcionalidades do sistema, incluindo consulta, criação, edição, remoção de dados e gerenciamento de usuários.
4. IF um usuário autenticado com perfil insuficiente tenta acessar uma funcionalidade restrita ao seu perfil, THEN THE Sistema SHALL bloquear o acesso e redirecionar o usuário para a página /access-denied.
5. IF um usuário autenticado não possui perfil atribuído, THEN THE Sistema SHALL bloquear o acesso a qualquer funcionalidade e redirecionar o usuário para a página /access-denied.

### Requisito 3: Criação do Primeiro Administrador

**User Story:** Como um operador de infraestrutura, eu quero que o primeiro administrador seja criado automaticamente via variáveis de ambiente, para que o sistema possa ser utilizado logo após a implantação.

#### Critérios de Aceitação

1. WHEN a aplicação inicia e não existe nenhum usuário na tabela ProductManager-Users, THE Sistema SHALL criar um usuário com role "Admin" utilizando os valores das variáveis de ambiente INITIAL_ADMIN_NAME, INITIAL_ADMIN_EMAIL e INITIAL_ADMIN_PASSWORD, armazenando a senha como hash (nunca em texto puro).
2. WHEN o primeiro administrador é criado automaticamente, THE Sistema SHALL definir o atributo MustChangePassword como true, forçando a troca de senha no primeiro login.
3. IF alguma das variáveis de ambiente INITIAL_ADMIN_NAME, INITIAL_ADMIN_EMAIL ou INITIAL_ADMIN_PASSWORD estiver ausente ou vazia, THEN THE Sistema SHALL registrar um erro no log e recusar a inicialização.
4. IF o valor de INITIAL_ADMIN_EMAIL não estiver em formato de email válido (contendo exatamente um caractere "@" seguido de pelo menos um caractere "." no domínio), THEN THE Sistema SHALL registrar um erro no log e recusar a inicialização.
5. WHEN a aplicação inicia e já existe pelo menos um usuário na tabela ProductManager-Users, THE Sistema SHALL ignorar as variáveis de ambiente INITIAL_ADMIN_NAME, INITIAL_ADMIN_EMAIL e INITIAL_ADMIN_PASSWORD e prosseguir com a inicialização sem criar novo usuário.

### Requisito 4: Data Protection Compartilhado

**User Story:** Como um operador de infraestrutura, eu quero que o Data Protection funcione em múltiplas instâncias, para que os cookies sejam válidos em qualquer instância do Elastic Beanstalk.

#### Critérios de Aceitação

1. THE Sistema SHALL armazenar as chaves do Data Protection em local compartilhado (S3 ou DynamoDB) de forma que todas as instâncias do Elastic Beanstalk utilizem o mesmo conjunto de chaves para criptografia e validação de cookies.
2. WHEN uma nova instância inicia, THE Sistema SHALL carregar as chaves de Data Protection existentes do armazenamento compartilhado em no máximo 30 segundos após o início da aplicação.
3. IF o armazenamento compartilhado de chaves estiver indisponível durante a inicialização da instância, THEN THE Sistema SHALL impedir que a aplicação aceite requisições e registrar o erro, até que a conexão com o armazenamento seja restabelecida.
4. WHEN uma instância gera uma nova chave de Data Protection, THE Sistema SHALL persistir essa chave no armazenamento compartilhado antes de utilizá-la para proteger dados, garantindo que outras instâncias possam descriptografar cookies emitidos por essa instância.
5. THE Sistema SHALL descriptografar e validar com sucesso um cookie de autenticação emitido por qualquer instância quando a requisição subsequente for direcionada a uma instância diferente pelo ALB sem sticky sessions.

### Requisito 5: CRUD de Produtos

**User Story:** Como um administrador, eu quero gerenciar produtos com informações completas, para que eu tenha controle total do catálogo.

#### Critérios de Aceitação

1. WHEN um Admin submete dados válidos de um novo produto, THE Módulo_Produtos SHALL criar o produto na tabela ProductManager-Products com os campos: Name, Sku, Category, Description, Price, StockQuantity, LowStockThreshold, Status e ImageUrl.
2. IF um Admin submete um SKU que já existe ao criar ou atualizar um produto, THEN THE Módulo_Produtos SHALL rejeitar a operação e retornar uma mensagem de erro indicando que o SKU já está em uso, sem modificar nenhum registro existente.
3. WHEN um Admin atualiza dados de um produto existente, THE Módulo_Produtos SHALL persistir as alterações e registrar na auditoria o identificador do produto, o identificador do Admin, a data/hora da operação e os campos alterados.
4. WHEN um Admin exclui um produto, THE Módulo_Produtos SHALL realizar exclusão lógica definindo IsDeleted como true, preservando o registro no banco.
5. WHEN um Admin desativa um produto, THE Módulo_Produtos SHALL alterar o Status para Inactive sem excluir o produto.
6. THE Módulo_Produtos SHALL validar os dados do produto antes de persistir: Name obrigatório (máx. 200 caracteres), SKU obrigatório (máx. 50 caracteres, alfanumérico com hífens), Price maior ou igual a 0 e menor ou igual a 99.999.999,99, StockQuantity inteiro maior ou igual a 0 e menor ou igual a 99.999.999, LowStockThreshold inteiro maior ou igual a 0 e menor ou igual a 99.999.999.
7. IF um Admin submete dados de produto que não atendem às regras de validação definidas no critério 6, THEN THE Módulo_Produtos SHALL rejeitar a operação e retornar uma mensagem de erro indicando quais campos falharam na validação, sem persistir nenhum dado.

### Requisito 6: Pesquisa e Listagem de Produtos

**User Story:** Como um usuário, eu quero pesquisar e filtrar produtos, para que eu encontre rapidamente o que preciso.

#### Critérios de Aceitação

1. WHEN um usuário informa um termo de pesquisa com pelo menos 1 caractere, THE Módulo_Produtos SHALL buscar produtos cujo Name ou SKU contenha o termo informado, sem diferenciar maiúsculas de minúsculas.
2. WHERE filtros de categoria, situação ou estoque são selecionados, THE Módulo_Produtos SHALL restringir os resultados aplicando todos os filtros combinados com lógica AND.
3. THE Módulo_Produtos SHALL exibir os resultados com paginação, retornando no máximo 20 itens por página, incluindo na resposta o número total de itens encontrados, a página atual e o total de páginas.
4. WHEN um usuário seleciona um critério de ordenação, THE Módulo_Produtos SHALL ordenar os resultados pelo campo escolhido (Name, Price, StockQuantity, CreatedAt) na direção indicada (ascendente ou descendente), sendo ascendente o padrão quando nenhuma direção é especificada.
5. THE Módulo_Produtos SHALL excluir produtos com IsDeleted=true dos resultados de pesquisa e listagem.
6. IF a pesquisa ou filtragem não retorna nenhum resultado, THEN THE Módulo_Produtos SHALL exibir uma indicação de lista vazia sem mensagem de erro.
7. IF o termo de pesquisa estiver vazio ou não informado, THEN THE Módulo_Produtos SHALL retornar todos os produtos disponíveis respeitando os filtros aplicados e a paginação.

### Requisito 7: Controle de Estoque

**User Story:** Como um administrador, eu quero registrar movimentações de estoque, para que eu tenha rastreabilidade completa das entradas e saídas.

#### Critérios de Aceitação

1. WHEN um Admin registra uma movimentação de estoque com ProductId, MovementType (Entry, Exit, Adjustment), Reason (Purchase, Sale, Return, Loss, InventoryCorrection) e Quantity (valor inteiro entre 1 e 99.999), THE Módulo_Estoque SHALL criar um registro de movimentação contendo os campos: ProductId, MovementType, Reason, Quantity, PreviousQuantity, NewQuantity, UserId do operador e CreatedAt.
2. WHEN uma movimentação de entrada ou ajuste positivo é registrada, THE Módulo_Estoque SHALL atualizar o estoque do produto de forma atômica, somando a Quantity ao estoque atual.
3. WHEN uma movimentação de saída ou ajuste negativo é registrada, THE Módulo_Estoque SHALL atualizar o estoque do produto de forma atômica, subtraindo a Quantity do estoque atual.
4. IF uma movimentação de saída ou ajuste negativo resulta em estoque negativo, THEN THE Módulo_Estoque SHALL rejeitar a operação, não alterar o estoque do produto, e retornar mensagem de erro indicando que o estoque disponível é insuficiente.
5. IF o ProductId informado não corresponde a um produto existente, THEN THE Módulo_Estoque SHALL rejeitar a operação e retornar mensagem de erro indicando que o produto não foi encontrado.
6. WHEN um Admin consulta o histórico de movimentações de um produto, THE Módulo_Estoque SHALL retornar as movimentações ordenadas por data decrescente, em páginas de no máximo 20 registros, com suporte a navegação entre páginas.
7. THE Módulo_Estoque SHALL registrar o UserId do operador autenticado em cada movimentação, garantindo rastreabilidade de quem executou a operação.

### Requisito 8: Upload de Imagens

**User Story:** Como um administrador, eu quero fazer upload de imagens para os produtos, para que o catálogo tenha representação visual.

#### Critérios de Aceitação

1. WHEN um Admin faz upload de uma imagem, THE Módulo_Imagens SHALL validar que o formato é JPG, JPEG, PNG ou WEBP, que o tamanho não excede 5 MB e que as dimensões não excedem 4096x4096 pixels.
2. WHEN a validação da imagem é aprovada, THE Módulo_Imagens SHALL gerar um nome único (GUID) para o arquivo e armazená-lo no bucket S3 privado.
3. IF a gravação dos dados do produto no DynamoDB falha após o upload da imagem no S3, THEN THE Módulo_Imagens SHALL remover a imagem órfã do S3 em até 30 segundos; se a remoção falhar, o sistema SHALL registrar o evento para reconciliação posterior e retornar erro ao Admin indicando falha na operação.
4. WHEN um produto sem imagem é exibido, THE Sistema SHALL apresentar uma imagem padrão (placeholder).
5. WHEN uma imagem de produto é requisitada para exibição, THE Módulo_Imagens SHALL gerar uma URL pré-assinada com tempo de expiração de 1 hora.
6. THE Módulo_Imagens SHALL validar tanto a extensão do arquivo quanto o Content-Type do upload, rejeitando o arquivo com mensagem de erro indicando incompatibilidade quando a extensão e o Content-Type não correspondem a um dos formatos permitidos (JPG, JPEG, PNG, WEBP).
7. IF a validação da imagem falha (formato inválido, tamanho excedido, dimensões excedidas ou incompatibilidade extensão/Content-Type), THEN THE Módulo_Imagens SHALL rejeitar o upload, não armazenar o arquivo, e retornar ao Admin uma mensagem de erro indicando o motivo específico da rejeição.

### Requisito 9: Modelagem DynamoDB

**User Story:** Como um desenvolvedor, eu quero que os dados estejam organizados em tabelas DynamoDB otimizadas, para que o acesso seja eficiente e escalável.

#### Critérios de Aceitação

1. THE Sistema SHALL utilizar a tabela ProductManager-Users com PK=UserId e GSI por EmailNormalized (e-mail convertido para lowercase e sem espaços em branco nas extremidades) para busca por e-mail.
2. THE Sistema SHALL utilizar a tabela ProductManager-Products com PK=ProductId e GSIs por Sku, Name e Category para pesquisas otimizadas.
3. THE Sistema SHALL utilizar a tabela ProductManager-StockMovements com PK=ProductId e SK=CreatedAt#MovementId, onde CreatedAt segue o formato ISO 8601 (yyyy-MM-ddTHH:mm:ss.sssZ) em UTC, para consultas de histórico por produto ordenadas cronologicamente.
4. THE Sistema SHALL utilizar a tabela ProductManager-AuditLogs com PK=EntityType#EntityId, SK=CreatedAt#AuditId (CreatedAt em formato ISO 8601 UTC) e GSI por data para consultas temporais.
5. THE Sistema SHALL prefixar os nomes das tabelas com o identificador de ambiente (valores válidos: dev, staging, prod), resultando no formato {ambiente}-ProductManager-{NomeTabela} (ex: dev-ProductManager-Users, prod-ProductManager-Users) para separação por ambiente.
6. IF uma consulta por GSI não retornar itens correspondentes, THEN THE Sistema SHALL retornar uma coleção vazia sem erro.

### Requisito 10: Dashboard

**User Story:** Como um usuário, eu quero visualizar indicadores do sistema em um painel, para que eu tenha visão geral do estado dos produtos e estoque.

#### Critérios de Aceitação

1. WHEN um usuário autenticado acessa o Dashboard, THE Módulo_Dashboard SHALL calcular e exibir os seguintes indicadores: total de produtos ativos, total de produtos inativos, total de produtos sem estoque (StockQuantity igual a 0), total de produtos com estoque baixo e total de categorias distintas.
2. WHILE um usuário está autenticado com perfil Admin, THE Módulo_Dashboard SHALL exibir adicionalmente: total de usuários cadastrados, as últimas 10 alterações realizadas (exibindo data, usuário responsável e descrição da ação) e os últimos 10 produtos cadastrados (exibindo nome do produto e data de cadastro).
3. THE Módulo_Dashboard SHALL calcular estoque baixo como produtos cuja StockQuantity é menor ou igual ao LowStockThreshold definido para o produto.
4. IF algum dos indicadores do Dashboard resultar em valor zero, THEN THE Módulo_Dashboard SHALL exibir o valor "0" no respectivo indicador.

### Requisito 11: Gestão de Usuários

**User Story:** Como um administrador, eu quero gerenciar os usuários do sistema, para que eu controle quem acessa e com qual permissão.

#### Critérios de Aceitação

1. WHEN um Admin cria um novo usuário, THE Módulo_Admin SHALL armazenar o usuário na tabela ProductManager-Users com Name (entre 2 e 100 caracteres), Email (normalizado para lowercase, formato válido conforme RFC 5322 simplificado), PasswordHash, Role (Admin ou Viewer) e Status (Active, Blocked).
2. IF o Email informado na criação de usuário já existir na tabela ProductManager-Users, THEN THE Módulo_Admin SHALL rejeitar a operação e exibir mensagem de erro indicando que o email já está cadastrado.
3. WHEN um Admin bloqueia um usuário, THE Módulo_Admin SHALL alterar o Status para Blocked e invalidar todas as sessões ativas do usuário em até 5 segundos.
4. WHEN um Admin reseta a senha de um usuário, THE Módulo_Admin SHALL gerar uma nova senha temporária de no mínimo 12 caracteres, definir MustChangePassword como true e definir uma expiração de 24 horas para essa senha temporária.
5. IF um Admin tenta remover ou rebaixar o último usuário com perfil Admin, THEN THE Módulo_Admin SHALL rejeitar a operação e exibir mensagem de erro indicando que ao menos um Admin deve existir no sistema.
6. THE Módulo_Admin SHALL registrar todas as operações de gestão de usuários na auditoria, incluindo: tipo da operação, identificador do Admin executor, identificador do usuário afetado e data/hora da execução.

### Requisito 12: Auditoria

**User Story:** Como um administrador, eu quero que todas as ações sejam registradas, para que eu tenha rastreabilidade completa das operações realizadas.

#### Critérios de Aceitação

1. WHEN qualquer operação de criação, atualização ou exclusão é realizada, THE Sistema SHALL registrar na tabela ProductManager-AuditLogs: EntityType, EntityId, Action, UserId, UserEmail, OldValues (JSON com no máximo 65.535 caracteres), NewValues (JSON com no máximo 65.535 caracteres) e CreatedAt, de forma atômica com a operação original.
2. THE Sistema SHALL impedir a edição e exclusão de registros na tabela ProductManager-AuditLogs, garantindo a imutabilidade dos dados de auditoria.
3. WHEN um Admin consulta os registros de auditoria, THE Módulo_Admin SHALL exibir os registros com filtros por data, tipo de entidade e usuário, ordenados por CreatedAt decrescente, com paginação de 20 registros por página.
4. IF o registro de auditoria falhar durante uma operação, THEN THE Sistema SHALL reverter a operação original e exibir uma mensagem de erro indicando que a ação não pôde ser concluída.

### Requisito 13: API Interna REST

**User Story:** Como um desenvolvedor, eu quero endpoints REST para integração programática, para que funcionalidades possam ser acessadas por clientes HTTP.

#### Critérios de Aceitação

1. THE Módulo_API SHALL expor endpoints REST no caminho /api/products para operações CRUD de produtos (listar, obter por ID, criar, atualizar e remover), retornando e aceitando payloads no formato JSON com Content-Type application/json.
2. THE Módulo_API SHALL expor endpoints REST no caminho /api/admin/users para operações de gestão de usuários (listar, obter por ID, criar, atualizar e remover), restritas a usuários com papel Admin.
3. THE Módulo_API SHALL utilizar os mesmos serviços de negócio das páginas MVC, sem duplicar lógica.
4. THE Módulo_API SHALL retornar códigos HTTP 200 (sucesso), 201 (criação), 400 (validação), 401 (não autenticado), 403 (não autorizado), 404 (não encontrado), 409 (conflito) e 500 (erro interno), acompanhados de um corpo JSON contendo pelo menos os campos indicando o código de status e a descrição do erro.
5. WHILE o ambiente é Development, THE Módulo_API SHALL disponibilizar documentação Swagger em /swagger.
6. WHILE o ambiente é Production, THE Módulo_API SHALL desabilitar o endpoint /swagger.
7. IF uma requisição à API não incluir um token de autenticação válido, THEN THE Módulo_API SHALL rejeitar a requisição com código 401 e um corpo JSON indicando falha de autenticação.
8. WHEN um cliente requisitar um endpoint de listagem (/api/products ou /api/admin/users), THE Módulo_API SHALL suportar paginação por meio de parâmetros de página e tamanho de página, retornando no máximo 50 itens por página por padrão e incluindo na resposta o total de itens, a página atual e o total de páginas.

### Requisito 14: Health Check

**User Story:** Como um operador de infraestrutura, eu quero endpoints de verificação de saúde, para que o ALB e ferramentas de monitoramento avaliem o estado da aplicação.

#### Critérios de Aceitação

1. WHEN o endpoint GET /health é chamado, THE Módulo_HealthCheck SHALL retornar status 200 com corpo JSON contendo os campos "status" (valor "healthy") e "application" (valor "Product Manager AWS") em tempo inferior a 100ms.
2. WHEN o endpoint GET /health/ready é chamado, THE Módulo_HealthCheck SHALL verificar conectividade com DynamoDB, acesso ao bucket S3 e presença de configurações obrigatórias, retornando 200 se todas estão operacionais ou 503 se alguma falhou.
3. THE Módulo_HealthCheck SHALL incluir na resposta do endpoint /health/ready um array de verificações, cada uma com os campos "component" (nome do serviço verificado) e "status" (valores possíveis: "healthy" ou "unhealthy").
4. IF uma verificação individual do /health/ready exceder 5 segundos de timeout, THEN THE Módulo_HealthCheck SHALL considerar o componente como "unhealthy" e incluir o resultado na resposta sem bloquear as demais verificações.

### Requisito 15: Infraestrutura e Implantação Docker

**User Story:** Como um operador de infraestrutura, eu quero que a aplicação seja implantável via Docker no Elastic Beanstalk, para que o processo de deploy seja reprodutível e consistente.

#### Critérios de Aceitação

1. THE Sistema SHALL incluir um Dockerfile multi-stage com estágio de build (SDK .NET 8) e estágio de runtime (ASP.NET Runtime .NET 8), resultando em imagem final sem o SDK e sem arquivos-fonte.
2. THE Sistema SHALL incluir um arquivo Dockerrun.aws.json compatível com Elastic Beanstalk Single Container Docker, expondo a porta 8080.
3. THE Sistema SHALL obter toda a configuração exclusivamente por variáveis de ambiente, sem arquivos de configuração com segredos.
4. WHILE a variável ASPNETCORE_ENVIRONMENT é "Development", THE Sistema SHALL executar com Swagger habilitado e logs em nível Debug.
5. WHILE a variável ASPNETCORE_ENVIRONMENT é "Production", THE Sistema SHALL executar com Swagger desabilitado, logs em nível Information e mensagens de erro sem detalhes internos.
6. THE Sistema SHALL utilizar IAM Role associada às instâncias do Elastic Beanstalk com permissões restritas aos ARNs específicos das tabelas DynamoDB, bucket S3 e log groups do CloudWatch.
7. IF alguma variável de ambiente obrigatória (AWS_REGION, DYNAMODB_USERS_TABLE, DYNAMODB_PRODUCTS_TABLE, DYNAMODB_STOCK_TABLE, DYNAMODB_AUDIT_TABLE, S3_PRODUCTS_BUCKET) estiver ausente durante a inicialização, THEN THE Sistema SHALL falhar a inicialização com erro descritivo no log.

### Requisito 16: Logs Estruturados

**User Story:** Como um operador de infraestrutura, eu quero logs estruturados enviados ao CloudWatch, para que eu possa monitorar e diagnosticar problemas da aplicação.

#### Critérios de Aceitação

1. THE Módulo_Logs SHALL utilizar o logging estruturado nativo do ASP.NET Core (ILogger) com formato JSON.
2. THE Módulo_Logs SHALL registrar com nível Information as operações de negócio concluídas (criação, atualização, exclusão de produtos e usuários), com nível Warning as falhas de validação e tentativas de acesso negadas, e com nível Error as exceções e falhas de comunicação com DynamoDB ou S3, incluindo o tempo de execução em milissegundos para cada operação de acesso ao DynamoDB e ao S3.
3. THE Módulo_Logs SHALL garantir que senhas, hashes de senha, tokens e cookies nunca sejam incluídos em mensagens de log.
4. THE Sistema SHALL enviar logs para CloudWatch Logs utilizando a integração nativa do Elastic Beanstalk com Docker, incluindo em cada entrada de log os campos: Timestamp (ISO 8601), Level, Message, CorrelationId, UserId (quando autenticado), SourceContext e EventName.
5. WHEN uma requisição HTTP é recebida, THE Módulo_Logs SHALL gerar ou propagar um CorrelationId único e incluí-lo em todas as entradas de log produzidas durante o processamento daquela requisição.

### Requisito 17: Tratamento Global de Erros

**User Story:** Como um usuário, eu quero que erros sejam tratados de forma amigável, para que eu não veja informações técnicas nem fique sem orientação.

#### Critérios de Aceitação

1. THE Módulo_Erros SHALL capturar exceções não tratadas através de middleware global e redirecionar para a página /error, exibindo o correlation ID e uma mensagem orientando o usuário a tentar novamente ou entrar em contato com o suporte.
2. WHEN um erro ocorre, THE Módulo_Erros SHALL gerar um correlation ID no formato UUID v4 e exibi-lo ao usuário na página de erro para referência no suporte.
3. WHILE o ambiente é Production, THE Módulo_Erros SHALL ocultar detalhes internos do erro (stack trace, mensagens técnicas) nas páginas de erro, exibindo apenas o correlation ID e a mensagem orientativa.
4. WHEN um usuário acessa uma rota inexistente, THE Módulo_Erros SHALL redirecionar para a página /not-found com status HTTP 404.
5. WHEN um usuário sem permissão tenta acessar um recurso restrito, THE Módulo_Erros SHALL redirecionar para a página /access-denied com status HTTP 403.
6. IF um erro ocorre durante uma requisição assíncrona (AJAX/fetch), THEN THE Módulo_Erros SHALL retornar uma resposta JSON com o correlation ID e uma mensagem genérica de erro, sem expor detalhes técnicos em ambiente Production.
7. WHILE o ambiente é Development, THE Módulo_Erros SHALL exibir os detalhes internos do erro (stack trace, mensagem da exceção) nas páginas de erro, além do correlation ID.

### Requisito 18: Interface Visual Responsiva

**User Story:** Como um usuário, eu quero uma interface responsiva e intuitiva, para que eu utilize o sistema em diferentes dispositivos com boa experiência.

#### Critérios de Aceitação

1. THE Sistema SHALL utilizar Bootstrap para layout responsivo, garantindo que todas as páginas renderizem sem rolagem horizontal e com todos os elementos interativos acessíveis nos breakpoints padrão do Bootstrap (desktop ≥ 992px, tablet ≥ 768px, celular < 768px).
2. THE Sistema SHALL exibir menu de navegação com itens condicionais conforme o perfil do usuário autenticado: Admin visualiza todas as opções (produtos, estoque, usuários, auditoria, dashboard) e Viewer visualiza apenas opções de consulta (dashboard, listagem e detalhes de produtos).
3. WHEN um usuário inicia uma ação destrutiva (exclusão de produto, bloqueio de usuário, reset de senha), THE Sistema SHALL exibir diálogo de confirmação descrevendo a ação antes de executar a operação.
4. IF o usuário cancela o diálogo de confirmação de ação destrutiva, THEN THE Sistema SHALL abortar a operação sem realizar alterações no sistema.
5. WHEN uma operação realizada pelo usuário é concluída (sucesso, erro ou aviso), THE Sistema SHALL exibir uma mensagem de feedback visível por no mínimo 5 segundos, permitindo ao usuário dispensá-la manualmente antes do tempo.

### Requisito 19: Testes Automatizados

**User Story:** Como um desenvolvedor, eu quero testes automatizados abrangentes, para que eu tenha confiança na qualidade e na estabilidade do código.

#### Critérios de Aceitação

1. THE Sistema SHALL incluir testes unitários com xUnit para todas as camadas de serviço, cobrindo cenários de sucesso, validação de entrada inválida e tratamento de erros de dependências externas.
2. THE Sistema SHALL utilizar mocks para DynamoDB e S3 nos testes unitários, eliminando dependência de serviços externos, permitindo execução completa dos testes sem conexão à internet.
3. THE Sistema SHALL incluir testes de integração utilizando WebApplicationFactory para os endpoints da API (products, admin/users, health), cobrindo cenários de sucesso, validação e autorização.
4. FOR ALL operações de serialização e desserialização de dados para DynamoDB, THE Sistema SHALL incluir testes que garantam que serializar e depois desserializar produz um objeto equivalente ao original (propriedade round-trip).

### Requisito 20: Documentação do Projeto

**User Story:** Como um desenvolvedor ou operador, eu quero documentação completa, para que eu possa entender, executar e implantar o sistema sem conhecimento prévio.

#### Critérios de Aceitação

1. THE Sistema SHALL incluir um arquivo README.md contendo as seguintes seções: descrição do projeto, diagrama ou descrição da arquitetura, pré-requisitos com versões mínimas das ferramentas necessárias (SDK, Docker, AWS CLI), instruções passo a passo para execução local, estrutura de pastas do projeto e lista de comandos disponíveis (build, test, run).
2. THE Sistema SHALL incluir um arquivo IMPLANTACAO-AWS.md contendo seções dedicadas para cada etapa da implantação via Console AWS: criação das tabelas DynamoDB com chaves e GSIs, criação do bucket S3 privado, criação do ambiente Elastic Beanstalk com Docker, configuração da IAM Role com permissões mínimas e configuração das variáveis de ambiente obrigatórias.
3. THE Sistema SHALL incluir um arquivo .env.example contendo cada variável de ambiente referenciada no código da aplicação, com um comentário descritivo indicando o propósito e um valor de exemplo para cada variável.
4. THE Sistema SHALL incluir um arquivo .gitignore que exclua artefatos de build (bin/, obj/), diretórios de IDE (.vs/, .idea/), arquivos de usuário (*.user), arquivos de ambiente local (.env) e pacotes restaurados.
5. THE Sistema SHALL incluir um arquivo .http contendo requisições de exemplo para todos os endpoints expostos pelo Módulo_API (/api/products, /api/admin/users) e pelo Módulo_HealthCheck (/health, /health/ready), incluindo exemplos de requisições autenticadas.

### Requisito 21: Operação sem Estado Local

**User Story:** Como um operador de infraestrutura, eu quero que a aplicação funcione sem estado local, para que o ALB distribua requisições entre instâncias sem problemas.

#### Critérios de Aceitação

1. THE Sistema SHALL armazenar todos os dados de negócio, sessão e configuração exclusivamente no DynamoDB e S3, sem utilizar sistema de arquivos local nem cache in-memory vinculado a sessão de usuário para persistir estado entre requisições.
2. WHEN uma requisição autenticada é recebida por qualquer instância do Sistema atrás do ALB (mínimo de 2 instâncias, sem sticky sessions), THE Sistema SHALL processar a requisição com sucesso utilizando o cookie de sessão emitido por qualquer outra instância.
3. THE Sistema SHALL compartilhar chaves de Data Protection entre instâncias para garantir que cookies emitidos por uma instância sejam válidos em outra.
4. IF o armazenamento compartilhado de chaves de Data Protection está inacessível durante a inicialização de uma instância, THEN THE Sistema SHALL falhar a inicialização e reportar status unhealthy ao ALB, impedindo que a instância receba tráfego.
