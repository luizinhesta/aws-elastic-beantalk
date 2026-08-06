# Implementation Plan: Product Manager AWS

## Overview

Implementação de uma aplicação monolítica ASP.NET Core .NET 8 para gerenciamento de produtos, hospedada no AWS Elastic Beanstalk com Docker. A aplicação utiliza DynamoDB, S3, CloudWatch e autenticação baseada em cookies. O plano segue uma abordagem incremental, começando pela infraestrutura e modelos de dados, passando pelos serviços de negócio, e finalizando com integração, API REST e testes.

## Tasks

- [x] 1. Estrutura do projeto, configuração e modelos de dados
  - [x] 1.1 Criar estrutura de pastas e arquivo de solução
    - Criar solução `ProductManagerAws.sln` com projetos `src/ProductManagerAws.Web`, `tests/ProductManagerAws.UnitTests` e `tests/ProductManagerAws.IntegrationTests`
    - Criar diretórios: Controllers, ApiControllers, Views, Models, Services, Infrastructure/DynamoDb, Infrastructure/Storage, Infrastructure/Configuration, Middleware, Extensions, Filters, wwwroot
    - Adicionar pacotes NuGet: AWSSDK.DynamoDBv2, AWSSDK.S3, AWSSDK.Extensions.NETCore.Setup, FsCheck, FsCheck.Xunit, xUnit, Moq, Swashbuckle.AspNetCore
    - _Requisitos: 15.1, 20.1_

  - [x] 1.2 Configurar Program.cs com injeção de dependência e variáveis de ambiente
    - Configurar leitura de variáveis de ambiente obrigatórias (AWS_REGION, DYNAMODB_USERS_TABLE, DYNAMODB_PRODUCTS_TABLE, DYNAMODB_STOCK_TABLE, DYNAMODB_AUDIT_TABLE, S3_PRODUCTS_BUCKET)
    - Registrar serviços AWS (IAmazonDynamoDB, IAmazonS3) via DI
    - Configurar autenticação por cookies (HttpOnly, Secure, SameSite=Strict, SlidingExpiration=30min, AbsoluteExpiration=8h)
    - Configurar Data Protection com armazenamento compartilhado (S3)
    - Configurar Swagger condicional (habilitado apenas em Development)
    - Validar variáveis obrigatórias na inicialização e falhar com erro descritivo se ausentes
    - _Requisitos: 15.3, 15.4, 15.5, 15.7, 4.1, 4.2, 13.5, 13.6_

  - [x] 1.3 Criar modelos de domínio e entidades DynamoDB
    - Criar classes: User, Product, StockMovement, AuditLog com todos os campos definidos no design
    - Criar enums: MovementType (Entry, Exit, Adjustment), MovementReason (Purchase, Sale, Return, Loss, InventoryCorrection)
    - Criar records: AuthResult, CreateProductRequest, UpdateProductRequest, RegisterMovementRequest, AuditEntry
    - Criar classes de paginação: PagedResult<T>, ProductSearchRequest, AuditQueryRequest
    - _Requisitos: 9.1, 9.2, 9.3, 9.4, 9.5_

  - [x] 1.4 Implementar repositórios DynamoDB genérico e tipados
    - Criar interface IDynamoDbRepository<T> com operações CRUD, Query e Scan
    - Implementar DynamoDbRepository<T> com serialização/desserialização para formato DynamoDB
    - Implementar repositórios tipados: UserRepository, ProductRepository, StockMovementRepository, AuditLogRepository
    - Implementar prefixo de ambiente ({ambiente}-ProductManager-{NomeTabela}) via configuração
    - Implementar retry policy com exponential backoff (3 tentativas) para DynamoDB
    - _Requisitos: 9.1, 9.2, 9.3, 9.4, 9.5, 9.6_

  - [x]* 1.5 Escrever testes de propriedade para serialização round-trip DynamoDB
    - **Property 36: Serialização round-trip para DynamoDB**
    - Criar geradores FsCheck para User, Product, StockMovement e AuditLog
    - Verificar que serializar e desserializar produz objeto equivalente ao original
    - **Valida: Requisitos 19.4**

- [x] 2. Middleware cross-cutting e tratamento de erros
  - [x] 2.1 Implementar CorrelationIdMiddleware
    - Gerar ou propagar header X-Correlation-Id em cada requisição
    - Armazenar CorrelationId no HttpContext.Items para uso em logs
    - Incluir CorrelationId em todas as entradas de log via ILogger scope
    - _Requisitos: 16.5, 17.2_

  - [x] 2.2 Implementar GlobalErrorHandlingMiddleware
    - Capturar exceções não tratadas e gerar correlation ID (UUID v4)
    - Em Production: ocultar stack trace, exibir apenas correlation ID e mensagem orientativa
    - Em Development: exibir detalhes internos (stack trace, mensagem da exceção)
    - Para requisições AJAX/fetch: retornar JSON com correlation ID e mensagem genérica
    - Para páginas: redirecionar para /error
    - _Requisitos: 17.1, 17.2, 17.3, 17.6, 17.7_

  - [x] 2.3 Implementar páginas de erro (/error, /not-found, /access-denied)
    - Criar ErrorController com actions para Error, NotFound e AccessDenied
    - Criar views Razor para cada página de erro exibindo correlation ID e mensagem orientativa
    - Configurar rotas para /error, /not-found e /access-denied
    - _Requisitos: 17.1, 17.4, 17.5_

  - [x] 2.4 Configurar logging estruturado JSON para CloudWatch
    - Configurar ILogger com formato JSON (Timestamp ISO 8601, Level, Message, CorrelationId, UserId, SourceContext, EventName)
    - Implementar filtro de dados sensíveis para garantir que senhas, hashes, tokens e cookies nunca apareçam em logs
    - Configurar nível Debug para Development e Information para Production
    - _Requisitos: 16.1, 16.2, 16.3, 16.4_

  - [x]* 2.5 Escrever testes de propriedade para dados sensíveis em logs
    - **Property 35: Dados sensíveis nunca aparecem em logs**
    - Verificar que para qualquer operação envolvendo senhas, hashes, tokens ou cookies, nenhuma entrada de log contém esses valores
    - **Valida: Requisitos 16.3**

- [x] 3. Módulo de autenticação e autorização
  - [x] 3.1 Implementar AuthenticationService
    - Implementar IAuthenticationService com AuthenticateAsync, LogoutAsync, IsAccountLockedAsync, UnlockAccountAsync, InvalidateUserSessionsAsync
    - Utilizar PasswordHasher do ASP.NET Core para verificação de senhas
    - Implementar contador de tentativas falhas com bloqueio após 5 tentativas consecutivas
    - Resetar contador para zero em login bem-sucedido
    - Retornar mensagem genérica uniforme para qualquer falha (e-mail inexistente, senha incorreta, conta bloqueada)
    - _Requisitos: 1.1, 1.2, 1.3, 1.4_

  - [x]* 3.2 Escrever testes de propriedade para autenticação
    - **Property 1: Autenticação com credenciais válidas retorna sucesso e reseta contador**
    - **Property 2: Credenciais inválidas retornam mensagem genérica uniforme**
    - **Property 3: Bloqueio após 5 tentativas consecutivas**
    - **Valida: Requisitos 1.1, 1.2, 1.3**

  - [x] 3.3 Implementar AccountController (Login/Logout MVC)
    - Criar AccountController com actions Login (GET/POST) e Logout
    - Criar views Razor para formulário de login com token anti-CSRF
    - Configurar cookie de sessão com HttpOnly, Secure, SameSite=Strict
    - Implementar fluxo de troca obrigatória de senha (MustChangePassword)
    - Configurar expiração: sliding 30 minutos, absoluta 8 horas
    - _Requisitos: 1.1, 1.5, 1.7, 1.8_

  - [x] 3.4 Implementar políticas de autorização e filtros
    - Criar authorization policies para Admin e Viewer
    - Implementar filtro de validação anti-CSRF para POST, PUT, DELETE
    - Implementar redirecionamento para /access-denied quando perfil insuficiente
    - Garantir que Viewer acessa apenas funcionalidades de consulta
    - _Requisitos: 1.5, 1.6, 2.1, 2.2, 2.3, 2.4, 2.5_

  - [x]* 3.5 Escrever testes de propriedade para autorização
    - **Property 4: Requisições sem token CSRF válido são rejeitadas**
    - **Property 5: Viewer não pode executar operações de escrita**
    - **Property 6: Admin tem acesso a todas as funcionalidades**
    - **Valida: Requisitos 1.6, 2.2, 2.3, 2.4**

  - [x] 3.6 Implementar criação do primeiro administrador na inicialização
    - Implementar IHostedService ou lógica no startup que verifica se tabela ProductManager-Users está vazia
    - Se vazia: criar Admin usando INITIAL_ADMIN_NAME, INITIAL_ADMIN_EMAIL, INITIAL_ADMIN_PASSWORD com MustChangePassword=true
    - Validar formato de e-mail e presença de todas as variáveis; recusar inicialização com erro no log se inválido
    - Se tabela já contém usuários: ignorar variáveis e prosseguir
    - _Requisitos: 3.1, 3.2, 3.3, 3.4, 3.5_

  - [x]* 3.7 Escrever testes de propriedade para inicialização do primeiro admin
    - **Property 7: Variáveis de ambiente obrigatórias na inicialização do primeiro admin**
    - Verificar que subconjuntos incompletos ou e-mail inválido recusam a inicialização
    - **Valida: Requisitos 3.3, 3.4**

- [x] 4. Checkpoint - Verificar infraestrutura base e autenticação
  - Garantir que todos os testes passam, perguntar ao usuário se surgirem dúvidas.

- [x] 5. Módulo de produtos (CRUD)
  - [x] 5.1 Implementar ProductService
    - Implementar IProductService com CreateAsync, UpdateAsync, DeleteAsync, DeactivateAsync, GetByIdAsync, SearchAsync
    - Implementar validação de campos: Name (obrigatório, máx. 200), SKU (obrigatório, máx. 50, alfanumérico + hífens, único), Price (0-99.999.999,99), StockQuantity (0-99.999.999), LowStockThreshold (0-99.999.999)
    - Implementar exclusão lógica (IsDeleted=true)
    - Implementar desativação (Status=Inactive)
    - Integrar com AuditService para registro de alterações
    - _Requisitos: 5.1, 5.2, 5.3, 5.4, 5.5, 5.6, 5.7_

  - [x]* 5.2 Escrever testes de propriedade para criação e validação de produtos
    - **Property 8: Criação de produto persiste todos os campos corretamente**
    - **Property 9: SKU duplicado é rejeitado**
    - **Property 12: Validação de campos do produto rejeita dados inválidos sem persistir**
    - **Valida: Requisitos 5.1, 5.2, 5.6, 5.7**

  - [x]* 5.3 Escrever testes de propriedade para atualização e exclusão de produtos
    - **Property 10: Atualização de produto gera registro de auditoria**
    - **Property 11: Exclusão lógica preserva o registro**
    - **Valida: Requisitos 5.3, 5.4**

  - [x] 5.4 Implementar pesquisa e listagem de produtos
    - Implementar busca por Name ou SKU (case-insensitive, mínimo 1 caractere)
    - Implementar filtros combinados com lógica AND (categoria, situação, estoque)
    - Implementar paginação com máximo 20 itens por página, incluindo total de itens, página atual e total de páginas
    - Implementar ordenação por Name, Price, StockQuantity, CreatedAt (ascendente/descendente)
    - Excluir produtos com IsDeleted=true dos resultados
    - Retornar indicação de lista vazia quando nenhum resultado encontrado
    - _Requisitos: 6.1, 6.2, 6.3, 6.4, 6.5, 6.6, 6.7_

  - [x]* 5.5 Escrever testes de propriedade para pesquisa de produtos
    - **Property 13: Pesquisa retorna apenas produtos cujo Name ou SKU contém o termo**
    - **Property 14: Filtros são aplicados com lógica AND**
    - **Property 15: Paginação respeita limite de 20 itens e inclui metadados**
    - **Property 16: Ordenação respeita campo e direção**
    - **Property 17: Produtos com IsDeleted=true são excluídos dos resultados**
    - **Valida: Requisitos 6.1, 6.2, 6.3, 6.4, 6.5**

  - [x] 5.6 Implementar ProductsController (MVC)
    - Criar ProductsController com actions: Index, Details, Create, Edit, Delete, Deactivate
    - Criar views Razor para listagem com filtros, formulários de criação/edição, detalhes e confirmação de exclusão
    - Implementar tokens anti-CSRF em todos os formulários
    - Aplicar autorização (Admin para CUD, Admin/Viewer para leitura)
    - _Requisitos: 5.1, 5.3, 5.4, 5.5, 6.1, 6.2, 18.1, 18.3, 18.4_

- [x] 6. Módulo de estoque
  - [x] 6.1 Implementar StockMovementService
    - Implementar IStockMovementService com RegisterMovementAsync e GetHistoryAsync
    - Implementar atualização atômica de estoque via ConditionExpression do DynamoDB
    - Registrar PreviousQuantity e NewQuantity em cada movimentação
    - Validar: Quantity entre 1 e 99.999, ProductId existente, estoque suficiente para saídas
    - Rejeitar operação se estoque resultante for negativo
    - Integrar com AuditService e registrar UserId do operador
    - _Requisitos: 7.1, 7.2, 7.3, 7.4, 7.5, 7.7_

  - [x]* 6.2 Escrever testes de propriedade para movimentação de estoque
    - **Property 18: Invariante aritmética de movimentação de estoque**
    - **Property 19: Movimentação de saída com estoque insuficiente é rejeitada**
    - **Property 20: Movimentação com ProductId inexistente é rejeitada**
    - **Property 21: Histórico de movimentações ordenado por data decrescente com paginação**
    - **Valida: Requisitos 7.1, 7.2, 7.3, 7.4, 7.5, 7.6**

  - [x] 6.3 Implementar StockController (MVC)
    - Criar StockController com actions para registrar movimentação e consultar histórico
    - Criar views Razor para formulário de movimentação e listagem de histórico paginado
    - Aplicar autorização (apenas Admin pode registrar movimentações)
    - _Requisitos: 7.1, 7.6, 18.1_

- [x] 7. Módulo de imagens (S3)
  - [x] 7.1 Implementar ImageService
    - Implementar IImageService com UploadAsync, GetPresignedUrlAsync, DeleteAsync
    - Validar formato (JPG, JPEG, PNG, WEBP), tamanho (máx. 5MB), dimensões (máx. 4096x4096)
    - Validar compatibilidade entre extensão do arquivo e Content-Type
    - Gerar nome GUID único para arquivo no S3
    - Gerar URLs pré-assinadas com expiração de 1 hora
    - Implementar compensação: remover imagem órfã do S3 se DynamoDB falhar (até 30s)
    - Registrar evento para reconciliação se remoção da imagem falhar
    - _Requisitos: 8.1, 8.2, 8.3, 8.5, 8.6, 8.7_

  - [x]* 7.2 Escrever testes de propriedade para validação de imagens
    - **Property 22: Validação de imagem rejeita arquivos inválidos sem armazenar**
    - **Property 23: Upload válido gera nome GUID no S3**
    - **Valida: Requisitos 8.1, 8.2, 8.6, 8.7**

  - [x] 7.3 Integrar upload de imagem no fluxo de produto
    - Adicionar suporte a upload de imagem nos formulários de criação/edição de produto
    - Exibir imagem padrão (placeholder) quando produto não possui imagem
    - Exibir imagem do produto via URL pré-assinada
    - _Requisitos: 8.4, 8.5_

- [x] 8. Checkpoint - Verificar módulos de produto, estoque e imagens
  - Garantir que todos os testes passam, perguntar ao usuário se surgirem dúvidas.

- [x] 9. Módulo de administração de usuários
  - [x] 9.1 Implementar UserManagementService
    - Implementar IUserManagementService com CreateUserAsync, BlockUserAsync, UnblockUserAsync, ResetPasswordAsync, UpdateRoleAsync, DeleteUserAsync, ListUsersAsync, GetByIdAsync
    - Normalizar e-mail (lowercase, trim) e validar formato RFC 5322 simplificado
    - Rejeitar criação com e-mail duplicado
    - Impedir remoção ou rebaixamento do último Admin
    - Bloqueio invalida sessões ativas em até 5 segundos
    - Reset de senha gera senha temporária (mín. 12 chars) com expiração de 24 horas e MustChangePassword=true
    - Integrar com AuditService para registrar todas as operações de gestão
    - _Requisitos: 11.1, 11.2, 11.3, 11.4, 11.5, 11.6_

  - [x]* 9.2 Escrever testes de propriedade para gestão de usuários
    - **Property 25: Criação de usuário com normalização de email**
    - **Property 26: Email duplicado na criação de usuário é rejeitado**
    - **Property 27: Reset de senha gera credencial temporária adequada**
    - **Property 28: Último Admin não pode ser removido ou rebaixado**
    - **Property 29: Operações de gestão registradas na auditoria**
    - **Valida: Requisitos 11.1, 11.2, 11.4, 11.5, 11.6**

  - [x] 9.3 Implementar UsersController (MVC)
    - Criar UsersController com actions: Index, Details, Create, Block, Unblock, ResetPassword, UpdateRole, Delete
    - Criar views Razor para listagem, formulários e confirmações de ações destrutivas
    - Aplicar autorização (apenas Admin)
    - Exibir diálogo de confirmação para ações destrutivas (bloqueio, reset, remoção)
    - _Requisitos: 11.1, 11.3, 11.4, 18.1, 18.3, 18.4_

- [x] 10. Módulo de auditoria
  - [x] 10.1 Implementar AuditService
    - Implementar IAuditService com RecordAsync e QueryAsync
    - Garantir registro atômico com operação original via transação DynamoDB
    - Garantir imutabilidade: sem operações de update ou delete na tabela de auditoria
    - Reverter operação original se registro de auditoria falhar
    - Limitar OldValues e NewValues a 65.535 caracteres
    - _Requisitos: 12.1, 12.2, 12.4_

  - [x]* 10.2 Escrever testes de propriedade para auditoria
    - **Property 30: Registro de auditoria atômico com operação original**
    - **Property 31: Consulta de auditoria com filtros e paginação**
    - **Valida: Requisitos 12.1, 12.3**

  - [x] 10.3 Implementar AuditController (MVC)
    - Criar AuditController com action Index para consulta de registros de auditoria
    - Criar view Razor com filtros por data, tipo de entidade e usuário
    - Implementar paginação de 20 registros por página, ordenados por CreatedAt decrescente
    - Aplicar autorização (apenas Admin)
    - _Requisitos: 12.3_

- [x] 11. Módulo de dashboard
  - [x] 11.1 Implementar DashboardService
    - Implementar IDashboardService com GetDashboardAsync
    - Calcular indicadores: total produtos ativos, inativos, sem estoque, estoque baixo, categorias distintas
    - Para Admin: total de usuários, últimas 10 alterações, últimos 10 produtos cadastrados
    - Estoque baixo = StockQuantity <= LowStockThreshold AND StockQuantity > 0
    - Exibir valor "0" quando indicador resultar em zero
    - _Requisitos: 10.1, 10.2, 10.3, 10.4_

  - [x]* 11.2 Escrever testes de propriedade para dashboard
    - **Property 24: Cálculo correto dos indicadores do Dashboard**
    - Verificar que indicadores são calculados corretamente para qualquer conjunto de produtos
    - **Valida: Requisitos 10.1, 10.3**

  - [x] 11.3 Implementar DashboardController (MVC)
    - Criar DashboardController com action Index
    - Criar view Razor com cards para indicadores, tabelas de últimas alterações e últimos produtos
    - Exibir conteúdo condicional conforme perfil (Admin vs Viewer)
    - Utilizar Bootstrap para layout responsivo
    - _Requisitos: 10.1, 10.2, 18.1, 18.2_

- [x] 12. Checkpoint - Verificar módulos de usuários, auditoria e dashboard
  - Garantir que todos os testes passam, perguntar ao usuário se surgirem dúvidas.

- [x] 13. API REST
  - [x] 13.1 Implementar ProductsApiController
    - Criar endpoints REST em /api/products: GET (listar paginado), GET/{id}, POST, PUT/{id}, DELETE/{id}
    - Reutilizar ProductService (mesma lógica de negócio das páginas MVC)
    - Retornar payloads JSON com Content-Type application/json
    - Implementar paginação com máximo 50 itens por página, incluindo metadados (total, página atual, total de páginas)
    - Retornar códigos HTTP corretos: 200, 201, 400, 401, 403, 404, 409, 500
    - Aplicar autorização (Admin para CUD, Admin/Viewer para leitura)
    - _Requisitos: 13.1, 13.3, 13.4, 13.8_

  - [x] 13.2 Implementar UsersApiController
    - Criar endpoints REST em /api/admin/users: GET (listar paginado), GET/{id}, POST, PUT/{id}, DELETE/{id}
    - Reutilizar UserManagementService (mesma lógica de negócio das páginas MVC)
    - Aplicar autorização (apenas Admin)
    - Retornar códigos HTTP corretos e corpo JSON com código de status e descrição do erro
    - _Requisitos: 13.2, 13.3, 13.4, 13.7, 13.8_

  - [x]* 13.3 Escrever testes de propriedade para API REST
    - **Property 32: Códigos HTTP corretos na API REST**
    - **Property 33: Requisição não autenticada retorna 401**
    - **Property 34: Paginação da API respeita limite de 50 itens**
    - **Valida: Requisitos 13.4, 13.7, 13.8**

  - [x] 13.4 Configurar Swagger/OpenAPI
    - Configurar Swashbuckle para gerar documentação em /swagger
    - Habilitar apenas em ambiente Development
    - Desabilitar em Production
    - _Requisitos: 13.5, 13.6_

- [x] 14. Módulo de health check
  - [x] 14.1 Implementar endpoints de health check
    - Implementar GET /health retornando 200 com {status: "healthy", application: "Product Manager AWS"} em < 100ms
    - Implementar GET /health/ready verificando: conectividade DynamoDB, acesso S3, configurações obrigatórias
    - Retornar 200 se todos operacionais, 503 se algum falhou
    - Incluir array de verificações com campos "component" e "status" (healthy/unhealthy)
    - Timeout de 5 segundos por componente (considerar unhealthy se exceder)
    - _Requisitos: 14.1, 14.2, 14.3, 14.4_

- [x] 15. Interface visual e layout
  - [x] 15.1 Implementar layout compartilhado e navegação
    - Criar _Layout.cshtml com Bootstrap para layout responsivo
    - Implementar menu de navegação condicional por perfil (Admin: todos os itens; Viewer: dashboard e produtos somente leitura)
    - Implementar mensagens de feedback (sucesso, erro, aviso) visíveis por mín. 5 segundos, dispensáveis manualmente
    - Garantir renderização correta nos breakpoints desktop (≥992px), tablet (≥768px) e celular (<768px)
    - _Requisitos: 18.1, 18.2, 18.5_

  - [x] 15.2 Implementar diálogos de confirmação para ações destrutivas
    - Criar componente JS para diálogos de confirmação antes de exclusão, bloqueio e reset de senha
    - Abortar operação se usuário cancelar
    - _Requisitos: 18.3, 18.4_

- [x] 16. Checkpoint - Verificar API REST, health check e interface visual
  - Garantir que todos os testes passam, perguntar ao usuário se surgirem dúvidas.

- [x] 17. Data Protection compartilhado e operação stateless
  - [x] 17.1 Implementar armazenamento compartilhado de chaves Data Protection
    - Configurar Data Protection para armazenar chaves no S3 (bucket compartilhado)
    - Garantir que todas as instâncias carregam as mesmas chaves em até 30 segundos
    - Bloquear inicialização se armazenamento compartilhado estiver indisponível
    - Persistir novas chaves no armazenamento antes de utilizá-las
    - Garantir que cookies emitidos por qualquer instância são válidos em todas as outras
    - _Requisitos: 4.1, 4.2, 4.3, 4.4, 4.5, 21.1, 21.2, 21.3, 21.4_

- [x] 18. Infraestrutura Docker e implantação
  - [x] 18.1 Criar Dockerfile multi-stage
    - Estágio de build com SDK .NET 8
    - Estágio de runtime com ASP.NET Runtime .NET 8
    - Imagem final sem SDK e sem arquivos-fonte
    - Expor porta 8080
    - _Requisitos: 15.1, 15.2_

  - [x] 18.2 Criar Dockerrun.aws.json e docker-compose.yml
    - Criar Dockerrun.aws.json compatível com Elastic Beanstalk Single Container Docker, expondo porta 8080
    - Criar docker-compose.yml para execução local com DynamoDB Local e LocalStack (S3)
    - _Requisitos: 15.2_

  - [x] 18.3 Criar arquivos de documentação e configuração
    - Criar README.md com: descrição, arquitetura, pré-requisitos, instruções de execução local, estrutura de pastas, comandos disponíveis
    - Criar IMPLANTACAO-AWS.md com: criação de tabelas DynamoDB, bucket S3, ambiente Elastic Beanstalk, IAM Role, variáveis de ambiente
    - Criar .env.example com todas as variáveis de ambiente referenciadas, com comentários e valores de exemplo
    - Criar .gitignore excluindo bin/, obj/, .vs/, .idea/, *.user, .env, pacotes restaurados
    - Criar arquivo .http com requisições de exemplo para todos os endpoints da API e health check
    - _Requisitos: 20.1, 20.2, 20.3, 20.4, 20.5_

- [x] 19. Testes de integração
  - [x]* 19.1 Implementar testes de integração para API de produtos
    - Configurar CustomWebApplicationFactory com mocks de DynamoDB e S3
    - Testar endpoints CRUD de produtos: cenários de sucesso, validação e autorização
    - _Requisitos: 19.3_

  - [x]* 19.2 Implementar testes de integração para API de usuários
    - Testar endpoints CRUD de usuários: cenários de sucesso, validação e autorização
    - Testar rejeição de requisições não autenticadas (401)
    - _Requisitos: 19.3_

  - [x]* 19.3 Implementar testes de integração para health check
    - Testar GET /health retorna 200 com corpo correto
    - Testar GET /health/ready com dependências saudáveis (200) e com falhas (503)
    - _Requisitos: 19.3_

  - [x]* 19.4 Implementar testes de integração para fluxo de autenticação
    - Testar login com credenciais válidas e inválidas
    - Testar bloqueio após 5 tentativas
    - Testar expiração de sessão
    - _Requisitos: 19.3_

- [x] 20. Checkpoint final - Garantir integridade completa
  - Garantir que todos os testes passam, perguntar ao usuário se surgirem dúvidas.

## Notes

- Tarefas marcadas com `*` são opcionais e podem ser puladas para um MVP mais rápido
- Cada tarefa referencia requisitos específicos para rastreabilidade
- Checkpoints garantem validação incremental ao longo do desenvolvimento
- Testes de propriedade validam propriedades universais de corretude (FsCheck)
- Testes unitários validam exemplos específicos e edge cases (xUnit + Moq)
- Testes de integração validam fluxos end-to-end (WebApplicationFactory)
- A linguagem de implementação é C# com ASP.NET Core .NET 8
- Todos os mocks de DynamoDB e S3 são in-memory para permitir execução sem internet

## Task Dependency Graph

```json
{
  "waves": [
    { "id": 0, "tasks": ["1.1"] },
    { "id": 1, "tasks": ["1.2", "1.3"] },
    { "id": 2, "tasks": ["1.4"] },
    { "id": 3, "tasks": ["1.5", "2.1", "2.4"] },
    { "id": 4, "tasks": ["2.2", "2.3", "2.5"] },
    { "id": 5, "tasks": ["3.1", "3.6"] },
    { "id": 6, "tasks": ["3.2", "3.3", "3.4", "3.7"] },
    { "id": 7, "tasks": ["3.5"] },
    { "id": 8, "tasks": ["5.1", "6.1", "7.1", "10.1"] },
    { "id": 9, "tasks": ["5.2", "5.3", "5.4", "6.2", "7.2", "10.2"] },
    { "id": 10, "tasks": ["5.5", "5.6", "6.3", "7.3", "10.3"] },
    { "id": 11, "tasks": ["9.1", "11.1"] },
    { "id": 12, "tasks": ["9.2", "9.3", "11.2", "11.3"] },
    { "id": 13, "tasks": ["13.1", "13.2", "14.1"] },
    { "id": 14, "tasks": ["13.3", "13.4"] },
    { "id": 15, "tasks": ["15.1", "15.2"] },
    { "id": 16, "tasks": ["17.1", "18.1"] },
    { "id": 17, "tasks": ["18.2", "18.3"] },
    { "id": 18, "tasks": ["19.1", "19.2", "19.3", "19.4"] }
  ]
}
```
