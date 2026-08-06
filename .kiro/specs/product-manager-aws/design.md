# Documento de Design — Product Manager AWS

## Overview

O Product Manager AWS é uma aplicação monolítica desenvolvida em ASP.NET Core .NET 8, hospedada no AWS Elastic Beanstalk com Docker. A arquitetura segue o padrão de aplicação web monolítica com separação em camadas (Presentation, Application/Services, Infrastructure), eliminando a necessidade de microserviços, Lambda ou API Gateway.

### Decisões Arquiteturais Principais

| Decisão | Justificativa |
|---------|---------------|
| Monólito em ASP.NET Core 8 | Simplicidade operacional, menor latência entre camadas, deploy unificado |
| DynamoDB como banco de dados | Escalabilidade automática, sem gerenciamento de servidor, modelo flexível de documentos |
| S3 para imagens | Armazenamento durável e econômico com suporte a URLs pré-assinadas |
| Elastic Beanstalk com Docker | Deploy reprodutível, auto-scaling, health checks integrados com ALB |
| Cookie-based auth | Compatível com páginas MVC/Razor sem necessidade de token management no frontend |
| Data Protection compartilhado | Permite operação stateless com múltiplas instâncias atrás do ALB |

### Restrições

- **NÃO** utilizar AWS Lambda
- **NÃO** utilizar API Gateway
- **NÃO** utilizar ECS
- **NÃO** utilizar banco de dados relacional
- Toda configuração via variáveis de ambiente (sem arquivos de segredo)
- Operação sem estado local (stateless)

---

## Architecture

### Diagrama de Arquitetura de Alto Nível

```mermaid
graph TB
    subgraph "AWS Cloud"
        subgraph "Elastic Beanstalk"
            ALB[Application Load Balancer]
            subgraph "EC2 Instances"
                I1[Instância 1<br/>Docker Container]
                I2[Instância N<br/>Docker Container]
            end
        end
        
        subgraph "Armazenamento"
            DDB[(DynamoDB<br/>4 Tabelas)]
            S3[(S3 Bucket<br/>Imagens)]
        end
        
        subgraph "Observabilidade"
            CW[CloudWatch Logs]
        end
        
        subgraph "Segurança"
            IAM[IAM Role<br/>Instância EC2]
            DP[Data Protection Keys<br/>S3/DynamoDB]
        end
    end
    
    User[Usuário/Browser] --> ALB
    ALB --> I1
    ALB --> I2
    I1 --> DDB
    I2 --> DDB
    I1 --> S3
    I2 --> S3
    I1 --> CW
    I2 --> CW
    I1 -.-> DP
    I2 -.-> DP
    IAM -.-> I1
    IAM -.-> I2
```

### Diagrama de Camadas da Aplicação

```mermaid
graph TB
    subgraph "Presentation Layer"
        MVC[MVC Controllers<br/>Razor Views]
        API[API Controllers<br/>REST JSON]
    end
    
    subgraph "Application Layer"
        AUTH[AuthenticationService]
        PROD[ProductService]
        STOCK[StockMovementService]
        IMG[ImageService]
        USR[UserManagementService]
        AUDIT[AuditService]
        DASH[DashboardService]
    end
    
    subgraph "Infrastructure Layer"
        DYNAMO[DynamoDbRepository<br/>Generic + Typed]
        S3SVC[S3StorageService]
        CWLOG[CloudWatch Logger]
    end
    
    subgraph "Cross-Cutting"
        ERRH[Error Handling Middleware]
        CORR[Correlation ID Middleware]
        CSRF[Anti-CSRF Validation]
        AUTHZ[Authorization Policies]
    end
    
    MVC --> AUTH
    MVC --> PROD
    MVC --> STOCK
    MVC --> IMG
    MVC --> USR
    MVC --> DASH
    API --> AUTH
    API --> PROD
    API --> STOCK
    API --> USR
    
    AUTH --> DYNAMO
    PROD --> DYNAMO
    PROD --> AUDIT
    STOCK --> DYNAMO
    STOCK --> AUDIT
    IMG --> S3SVC
    USR --> DYNAMO
    USR --> AUDIT
    DASH --> DYNAMO
    AUDIT --> DYNAMO
```

### Estrutura de Pastas do Projeto

```
ProductManagerAws/
├── src/
│   └── ProductManagerAws.Web/
│       ├── Controllers/           # MVC Controllers (páginas)
│       ├── ApiControllers/        # REST API Controllers
│       ├── Views/                 # Razor Views (.cshtml)
│       ├── Models/                # ViewModels e DTOs
│       ├── Services/              # Camada de aplicação (regras de negócio)
│       ├── Infrastructure/        # Acesso a DynamoDB, S3, CloudWatch
│       │   ├── DynamoDb/          # Repositórios DynamoDB
│       │   ├── Storage/           # Serviço S3
│       │   └── Configuration/    # Configuração e startup
│       ├── Middleware/            # Error handling, Correlation ID
│       ├── Extensions/            # Extension methods
│       ├── Filters/               # Action Filters (Authorization, Validation)
│       └── wwwroot/               # Arquivos estáticos (CSS, JS)
├── tests/
│   ├── ProductManagerAws.UnitTests/
│   └── ProductManagerAws.IntegrationTests/
├── Dockerfile
├── Dockerrun.aws.json
├── docker-compose.yml
├── .env.example
├── README.md
├── IMPLANTACAO-AWS.md
└── ProductManagerAws.sln
```

---

## Components and Interfaces

### 1. Módulo de Autenticação (AuthenticationService)

**Responsabilidade:** Login, logout, gerenciamento de sessão, proteção contra ataques de força bruta.

```csharp
public interface IAuthenticationService
{
    Task<AuthResult> AuthenticateAsync(string email, string password);
    Task LogoutAsync(string userId);
    Task<bool> IsAccountLockedAsync(string email);
    Task UnlockAccountAsync(string userId);
    Task InvalidateUserSessionsAsync(string userId);
}

public record AuthResult(
    bool Success,
    string? UserId,
    string? Role,
    string? ErrorMessage,
    bool MustChangePassword
);
```

**Configuração de Cookies:**
- `HttpOnly = true`
- `Secure = true`
- `SameSite = Strict`
- `SlidingExpiration = 30 minutos`
- `AbsoluteExpiration = 8 horas`

**Mecanismo de Lockout:**
- Contador de tentativas falhas por e-mail no DynamoDB
- Bloqueio após 5 tentativas consecutivas
- Desbloqueio apenas por Admin

### 2. Módulo de Produtos (ProductService)

**Responsabilidade:** CRUD completo de produtos com validação, exclusão lógica e integração com auditoria.

```csharp
public interface IProductService
{
    Task<Result<Product>> CreateAsync(CreateProductRequest request, string userId);
    Task<Result<Product>> UpdateAsync(string productId, UpdateProductRequest request, string userId);
    Task<Result> DeleteAsync(string productId, string userId);
    Task<Result> DeactivateAsync(string productId, string userId);
    Task<Product?> GetByIdAsync(string productId);
    Task<PagedResult<Product>> SearchAsync(ProductSearchRequest request);
}

public record CreateProductRequest(
    string Name,
    string Sku,
    string Category,
    string? Description,
    decimal Price,
    int StockQuantity,
    int LowStockThreshold,
    string? ImageUrl
);
```

**Regras de Validação:**
- Name: obrigatório, máx. 200 caracteres
- SKU: obrigatório, máx. 50 caracteres, alfanumérico com hífens, único
- Price: 0 ≤ valor ≤ 99.999.999,99
- StockQuantity: 0 ≤ valor ≤ 99.999.999 (inteiro)
- LowStockThreshold: 0 ≤ valor ≤ 99.999.999 (inteiro)

### 3. Módulo de Estoque (StockMovementService)

**Responsabilidade:** Registro de movimentações e atualização atômica do estoque.

```csharp
public interface IStockMovementService
{
    Task<Result<StockMovement>> RegisterMovementAsync(RegisterMovementRequest request, string userId);
    Task<PagedResult<StockMovement>> GetHistoryAsync(string productId, int page, int pageSize);
}

public record RegisterMovementRequest(
    string ProductId,
    MovementType Type,      // Entry, Exit, Adjustment
    MovementReason Reason,  // Purchase, Sale, Return, Loss, InventoryCorrection
    int Quantity            // 1 a 99.999
);

public enum MovementType { Entry, Exit, Adjustment }
public enum MovementReason { Purchase, Sale, Return, Loss, InventoryCorrection }
```

**Operação Atômica:**
- Utiliza `ConditionExpression` do DynamoDB para garantir atomicidade
- Movimentações de saída verificam estoque suficiente antes de processar
- `PreviousQuantity` e `NewQuantity` registrados na movimentação

### 4. Módulo de Imagens (ImageService)

**Responsabilidade:** Upload, validação e geração de URLs pré-assinadas para imagens no S3.

```csharp
public interface IImageService
{
    Task<Result<ImageUploadResult>> UploadAsync(Stream imageStream, string fileName, string contentType);
    Task<string> GetPresignedUrlAsync(string imageKey);
    Task DeleteAsync(string imageKey);
}

public record ImageUploadResult(string ImageKey, string ImageUrl);
```

**Validações:**
- Formatos permitidos: JPG, JPEG, PNG, WEBP
- Tamanho máximo: 5 MB
- Dimensões máximas: 4096×4096 pixels
- Extensão do arquivo deve coincidir com Content-Type
- Nome do arquivo no S3: GUID gerado pelo sistema

**Compensação de Falha:**
- Se o DynamoDB falhar após upload no S3, a imagem órfã é removida do S3 em até 30 segundos
- Se a remoção falhar, evento é registrado no log para reconciliação posterior

### 5. Módulo de Administração de Usuários (UserManagementService)

**Responsabilidade:** CRUD de usuários, bloqueio/desbloqueio, reset de senha.

```csharp
public interface IUserManagementService
{
    Task<Result<User>> CreateUserAsync(CreateUserRequest request, string adminUserId);
    Task<Result> BlockUserAsync(string userId, string adminUserId);
    Task<Result> UnblockUserAsync(string userId, string adminUserId);
    Task<Result<string>> ResetPasswordAsync(string userId, string adminUserId);
    Task<Result> UpdateRoleAsync(string userId, string newRole, string adminUserId);
    Task<Result> DeleteUserAsync(string userId, string adminUserId);
    Task<PagedResult<User>> ListUsersAsync(int page, int pageSize);
    Task<User?> GetByIdAsync(string userId);
}
```

**Proteções:**
- Impede remoção ou rebaixamento do último Admin
- Bloqueio invalida sessões ativas em até 5 segundos
- Senha temporária: mínimo 12 caracteres, expira em 24 horas
- E-mail normalizado para lowercase, validação RFC 5322 simplificada

### 6. Módulo de Auditoria (AuditService)

**Responsabilidade:** Registro imutável de todas as operações de criação, atualização e exclusão.

```csharp
public interface IAuditService
{
    Task RecordAsync(AuditEntry entry);
    Task<PagedResult<AuditLog>> QueryAsync(AuditQueryRequest request);
}

public record AuditEntry(
    string EntityType,
    string EntityId,
    string Action,
    string UserId,
    string UserEmail,
    string? OldValues,  // JSON, máx. 65.535 caracteres
    string? NewValues   // JSON, máx. 65.535 caracteres
);
```

**Garantias:**
- Registro atômico com a operação original (transação DynamoDB)
- Imutabilidade: sem operações de update ou delete na tabela de auditoria
- Se o registro de auditoria falhar, a operação original é revertida

### 7. Módulo de Dashboard (DashboardService)

**Responsabilidade:** Cálculo e exibição de indicadores.

```csharp
public interface IDashboardService
{
    Task<DashboardData> GetDashboardAsync(string userRole);
}

public record DashboardData(
    int TotalActiveProducts,
    int TotalInactiveProducts,
    int TotalOutOfStockProducts,
    int TotalLowStockProducts,
    int TotalCategories,
    // Apenas para Admin:
    int? TotalUsers,
    IReadOnlyList<RecentChange>? RecentChanges,    // Últimas 10
    IReadOnlyList<RecentProduct>? RecentProducts    // Últimos 10
);
```

### 8. Módulo de Health Check (HealthCheckService)

**Responsabilidade:** Verificações de saúde para ALB e ferramentas de monitoramento.

```csharp
// GET /health — resposta < 100ms
public record HealthResponse(string Status, string Application);

// GET /health/ready — verifica DynamoDB, S3, configuração
public record ReadinessResponse(
    string Status,
    IReadOnlyList<ComponentCheck> Checks
);

public record ComponentCheck(string Component, string Status);
```

**Timeout por componente:** 5 segundos (componente marcado como "unhealthy" se exceder).

### 9. Módulo de API REST (ApiControllers)

**Responsabilidade:** Endpoints REST para integração programática.

| Rota | Método | Descrição | Acesso |
|------|--------|-----------|--------|
| `/api/products` | GET | Listar produtos (paginado) | Admin, Viewer |
| `/api/products/{id}` | GET | Obter produto por ID | Admin, Viewer |
| `/api/products` | POST | Criar produto | Admin |
| `/api/products/{id}` | PUT | Atualizar produto | Admin |
| `/api/products/{id}` | DELETE | Remover produto (lógico) | Admin |
| `/api/admin/users` | GET | Listar usuários | Admin |
| `/api/admin/users/{id}` | GET | Obter usuário por ID | Admin |
| `/api/admin/users` | POST | Criar usuário | Admin |
| `/api/admin/users/{id}` | PUT | Atualizar usuário | Admin |
| `/api/admin/users/{id}` | DELETE | Remover usuário | Admin |

**Paginação padrão:** máximo 50 itens por página.

**Códigos HTTP:** 200, 201, 400, 401, 403, 404, 409, 500.

### 10. Middlewares Cross-Cutting

```csharp
// Correlation ID Middleware
public class CorrelationIdMiddleware
{
    // Gera ou propaga X-Correlation-Id em cada requisição
    // Inclui no HttpContext.Items para uso em logs
}

// Error Handling Middleware
public class GlobalErrorHandlingMiddleware
{
    // Captura exceções não tratadas
    // Gera UUID v4 como correlation ID
    // Em Production: oculta stack trace
    // Em Development: exibe detalhes
    // Para requisições AJAX: retorna JSON
    // Para páginas: redireciona para /error
}
```

---

## Data Models

### Tabela: ProductManager-Users

| Campo | Tipo | Descrição |
|-------|------|-----------|
| UserId (PK) | string | UUID v4 |
| Name | string | Nome do usuário (2-100 chars) |
| Email | string | E-mail original |
| EmailNormalized (GSI) | string | E-mail lowercase e trimado |
| PasswordHash | string | Hash BCrypt via PasswordHasher |
| Role | string | "Admin" ou "Viewer" |
| Status | string | "Active" ou "Blocked" |
| FailedLoginAttempts | int | Contador de falhas consecutivas |
| MustChangePassword | bool | Flag para troca obrigatória |
| PasswordExpiresAt | string? | ISO 8601, para senhas temporárias |
| CreatedAt | string | ISO 8601 UTC |
| UpdatedAt | string | ISO 8601 UTC |

**GSI:** `EmailNormalized-index` (PK: EmailNormalized)

### Tabela: ProductManager-Products

| Campo | Tipo | Descrição |
|-------|------|-----------|
| ProductId (PK) | string | UUID v4 |
| Name | string | Nome do produto (máx. 200 chars) |
| Sku | string | Código SKU (máx. 50 chars, alfanumérico + hífens) |
| Category | string | Categoria do produto |
| Description | string? | Descrição opcional |
| Price | decimal | Preço (0 a 99.999.999,99) |
| StockQuantity | int | Quantidade em estoque |
| LowStockThreshold | int | Limite para alerta de estoque baixo |
| Status | string | "Active" ou "Inactive" |
| IsDeleted | bool | Flag de exclusão lógica |
| ImageUrl | string? | Chave da imagem no S3 |
| CreatedAt | string | ISO 8601 UTC |
| UpdatedAt | string | ISO 8601 UTC |

**GSIs:**
- `Sku-index` (PK: Sku)
- `Name-index` (PK: Name) — para busca por nome
- `Category-index` (PK: Category) — para filtragem por categoria

### Tabela: ProductManager-StockMovements

| Campo | Tipo | Descrição |
|-------|------|-----------|
| ProductId (PK) | string | UUID v4 do produto |
| CreatedAt#MovementId (SK) | string | "2024-01-15T10:30:00.000Z#uuid" |
| MovementType | string | "Entry", "Exit" ou "Adjustment" |
| Reason | string | "Purchase", "Sale", "Return", "Loss", "InventoryCorrection" |
| Quantity | int | Quantidade movimentada (1 a 99.999) |
| PreviousQuantity | int | Estoque antes da operação |
| NewQuantity | int | Estoque após a operação |
| UserId | string | UUID do operador |
| CreatedAt | string | ISO 8601 UTC |

### Tabela: ProductManager-AuditLogs

| Campo | Tipo | Descrição |
|-------|------|-----------|
| EntityType#EntityId (PK) | string | Ex: "Product#uuid-do-produto" |
| CreatedAt#AuditId (SK) | string | "2024-01-15T10:30:00.000Z#uuid" |
| Action | string | "Create", "Update", "Delete" |
| UserId | string | UUID do executor |
| UserEmail | string | E-mail do executor |
| OldValues | string? | JSON (máx. 65.535 chars) |
| NewValues | string? | JSON (máx. 65.535 chars) |
| CreatedAt | string | ISO 8601 UTC |

**GSI:** `CreatedAt-index` (PK: date partition, SK: CreatedAt) — para consultas temporais

### Prefixo de Ambiente

Todas as tabelas seguem o formato: `{ambiente}-ProductManager-{NomeTabela}`

Exemplos:
- `dev-ProductManager-Users`
- `prod-ProductManager-Products`
- `staging-ProductManager-StockMovements`

### Diagrama de Relacionamento entre Entidades

```mermaid
erDiagram
    USER ||--o{ AUDIT_LOG : "executa ações"
    USER ||--o{ STOCK_MOVEMENT : "registra movimentações"
    PRODUCT ||--o{ STOCK_MOVEMENT : "possui movimentações"
    PRODUCT ||--o{ AUDIT_LOG : "é auditado"
    USER ||--o{ AUDIT_LOG : "é auditado"
    
    USER {
        string UserId PK
        string EmailNormalized GSI
        string Role
        string Status
    }
    
    PRODUCT {
        string ProductId PK
        string Sku GSI
        string Category GSI
        bool IsDeleted
    }
    
    STOCK_MOVEMENT {
        string ProductId PK
        string CreatedAt_MovementId SK
        string MovementType
        int Quantity
    }
    
    AUDIT_LOG {
        string EntityType_EntityId PK
        string CreatedAt_AuditId SK
        string Action
    }
```

---

## Correctness Properties

*Uma propriedade é uma característica ou comportamento que deve permanecer verdadeiro em todas as execuções válidas de um sistema — essencialmente, uma declaração formal sobre o que o sistema deve fazer. Propriedades servem como ponte entre especificações legíveis por humanos e garantias de corretude verificáveis por máquina.*

### Property 1: Autenticação com credenciais válidas retorna sucesso e reseta contador

*Para qualquer* par de credenciais válidas (e-mail existente e senha correta), `AuthenticateAsync` deve retornar `Success=true`, resetar `FailedLoginAttempts` para zero e incluir o `Role` correto do usuário no resultado.

**Validates: Requirements 1.1**

### Property 2: Credenciais inválidas retornam mensagem genérica uniforme

*Para qualquer* combinação de credenciais inválidas (e-mail inexistente, senha incorreta ou conta bloqueada), `AuthenticateAsync` deve retornar `Success=false` com a mesma mensagem de erro genérica, sem revelar se o e-mail existe, se a senha está errada ou se a conta está bloqueada.

**Validates: Requirements 1.2**

### Property 3: Bloqueio após 5 tentativas consecutivas

*Para qualquer* e-mail válido de um usuário ativo, após exatamente 5 chamadas consecutivas a `AuthenticateAsync` com senha incorreta, a conta deve ficar bloqueada e tentativas subsequentes com credenciais corretas devem ser rejeitadas até desbloqueio por Admin.

**Validates: Requirements 1.3**

### Property 4: Requisições sem token CSRF válido são rejeitadas

*Para qualquer* requisição POST, PUT ou DELETE com token anti-CSRF ausente ou inválido, o sistema deve rejeitar a requisição com erro de acesso negado sem processar a operação solicitada.

**Validates: Requirements 1.6**

### Property 5: Viewer não pode executar operações de escrita

*Para qualquer* rota de criação, edição ou remoção de dados, e *para qualquer* usuário com perfil Viewer, o sistema deve bloquear o acesso e redirecionar para `/access-denied`.

**Validates: Requirements 2.2, 2.4**

### Property 6: Admin tem acesso a todas as funcionalidades

*Para qualquer* rota do sistema (consulta, criação, edição, remoção, gerenciamento), e *para qualquer* usuário com perfil Admin ativo, o sistema deve conceder acesso à funcionalidade solicitada.

**Validates: Requirements 2.3**

### Property 7: Variáveis de ambiente obrigatórias na inicialização do primeiro admin

*Para qualquer* subconjunto incompleto das variáveis {INITIAL_ADMIN_NAME, INITIAL_ADMIN_EMAIL, INITIAL_ADMIN_PASSWORD} ou *para qualquer* valor de INITIAL_ADMIN_EMAIL que não seja um e-mail válido, o sistema deve recusar a inicialização e registrar erro no log.

**Validates: Requirements 3.3, 3.4**

### Property 8: Criação de produto persiste todos os campos corretamente

*Para qualquer* `CreateProductRequest` que satisfaz as regras de validação, `CreateAsync` deve criar um produto no banco com todos os campos correspondentes aos valores informados e Status="Active".

**Validates: Requirements 5.1**

### Property 9: SKU duplicado é rejeitado

*Para qualquer* SKU que já existe na tabela de produtos (mesmo em produtos com `IsDeleted=true`), tentativas de criar ou atualizar outro produto com esse SKU devem ser rejeitadas sem modificar registros existentes.

**Validates: Requirements 5.2**

### Property 10: Atualização de produto gera registro de auditoria

*Para qualquer* atualização válida de produto por um Admin, o sistema deve criar um registro na tabela de auditoria contendo o ProductId, UserId do Admin, data/hora e os campos com valores antigos e novos.

**Validates: Requirements 5.3**

### Property 11: Exclusão lógica preserva o registro

*Para qualquer* produto excluído, o campo `IsDeleted` deve ser `true` e o registro completo deve permanecer no banco de dados.

**Validates: Requirements 5.4**

### Property 12: Validação de campos do produto rejeita dados inválidos sem persistir

*Para qualquer* entrada que viola pelo menos uma regra de validação (Name vazio ou > 200 chars, SKU inválido, Price < 0 ou > 99.999.999,99, StockQuantity ou LowStockThreshold fora do range 0-99.999.999), a operação deve ser rejeitada com mensagens indicando quais campos falharam, e nenhum dado deve ser persistido.

**Validates: Requirements 5.6, 5.7**

### Property 13: Pesquisa retorna apenas produtos cujo Name ou SKU contém o termo (case-insensitive)

*Para qualquer* termo de busca com pelo menos 1 caractere, todos os resultados retornados devem ter o campo Name ou SKU contendo o termo informado, sem diferenciar maiúsculas de minúsculas.

**Validates: Requirements 6.1**

### Property 14: Filtros são aplicados com lógica AND

*Para qualquer* combinação de filtros (categoria, situação, estoque), todos os resultados retornados devem satisfazer todos os filtros selecionados simultaneamente.

**Validates: Requirements 6.2**

### Property 15: Paginação respeita limite de 20 itens e inclui metadados

*Para qualquer* consulta de pesquisa/listagem de produtos, cada página deve conter no máximo 20 itens e a resposta deve incluir total de itens, página atual e total de páginas.

**Validates: Requirements 6.3**

### Property 16: Ordenação respeita campo e direção

*Para qualquer* critério de ordenação (Name, Price, StockQuantity, CreatedAt) e *para qualquer* direção (ascendente ou descendente), os resultados devem estar ordenados corretamente pelo campo e direção especificados.

**Validates: Requirements 6.4**

### Property 17: Produtos com IsDeleted=true são excluídos dos resultados

*Para qualquer* busca ou listagem de produtos, nenhum resultado retornado deve ter `IsDeleted=true`.

**Validates: Requirements 6.5**

### Property 18: Invariante aritmética de movimentação de estoque

*Para qualquer* movimentação de estoque válida com Quantity Q: se o tipo é Entry, então `NewQuantity = PreviousQuantity + Q`; se o tipo é Exit, então `NewQuantity = PreviousQuantity - Q`. O registro deve conter ProductId, MovementType, Reason, Quantity, PreviousQuantity, NewQuantity, UserId e CreatedAt.

**Validates: Requirements 7.1, 7.2, 7.3, 7.7**

### Property 19: Movimentação de saída com estoque insuficiente é rejeitada

*Para qualquer* movimentação de saída ou ajuste negativo onde a Quantity excede o StockQuantity atual, a operação deve ser rejeitada sem alterar o estoque do produto.

**Validates: Requirements 7.4**

### Property 20: Movimentação com ProductId inexistente é rejeitada

*Para qualquer* ProductId que não corresponde a um produto existente na tabela, a operação de movimentação deve ser rejeitada com mensagem indicando que o produto não foi encontrado.

**Validates: Requirements 7.5**

### Property 21: Histórico de movimentações ordenado por data decrescente com paginação

*Para qualquer* produto com movimentações, o histórico retornado deve estar ordenado por `CreatedAt` decrescente, com no máximo 20 registros por página e suporte a navegação entre páginas.

**Validates: Requirements 7.6**

### Property 22: Validação de imagem rejeita arquivos inválidos sem armazenar

*Para qualquer* arquivo que não atende aos critérios de validação (formato ≠ JPG/JPEG/PNG/WEBP, tamanho > 5MB, dimensões > 4096×4096, ou extensão incompatível com Content-Type), o upload deve ser rejeitado, nenhum arquivo deve ser armazenado no S3, e a mensagem de erro deve indicar o motivo específico.

**Validates: Requirements 8.1, 8.6, 8.7**

### Property 23: Upload válido gera nome GUID no S3

*Para qualquer* upload de imagem que passa em todas as validações, o arquivo deve ser armazenado no S3 com um nome que é um GUID válido (UUID v4) como identificador.

**Validates: Requirements 8.2**

### Property 24: Cálculo correto dos indicadores do Dashboard

*Para qualquer* conjunto de produtos no banco, os indicadores do dashboard devem ser calculados corretamente: total de ativos = count(Status=Active AND IsDeleted=false), total de inativos = count(Status=Inactive AND IsDeleted=false), sem estoque = count(StockQuantity=0 AND IsDeleted=false), estoque baixo = count(StockQuantity <= LowStockThreshold AND StockQuantity > 0 AND IsDeleted=false), total de categorias = count(distinct Category).

**Validates: Requirements 10.1, 10.3**

### Property 25: Criação de usuário com normalização de email

*Para qualquer* `CreateUserRequest` válido, o usuário criado deve ter EmailNormalized = Email.Trim().ToLower(), Name entre 2-100 caracteres, Role como "Admin" ou "Viewer", e Status como "Active".

**Validates: Requirements 11.1**

### Property 26: Email duplicado na criação de usuário é rejeitado

*Para qualquer* email que já existe (normalizado) na tabela de usuários, a criação de novo usuário com esse email deve ser rejeitada.

**Validates: Requirements 11.2**

### Property 27: Reset de senha gera credencial temporária adequada

*Para qualquer* operação de reset de senha, a senha temporária gerada deve ter no mínimo 12 caracteres, `MustChangePassword` deve ser `true`, e a expiração deve ser definida para 24 horas no futuro.

**Validates: Requirements 11.4**

### Property 28: Último Admin não pode ser removido ou rebaixado

*Para qualquer* sistema com exatamente 1 usuário Admin, tentativas de remover esse Admin ou alterar seu Role para Viewer devem ser rejeitadas com mensagem de erro.

**Validates: Requirements 11.5**

### Property 29: Operações de gestão registradas na auditoria

*Para qualquer* operação de gestão de usuários (criação, bloqueio, desbloqueio, reset, alteração de role, remoção), o sistema deve registrar na auditoria o tipo da operação, Admin executor, usuário afetado e data/hora.

**Validates: Requirements 11.6**

### Property 30: Registro de auditoria atômico com operação original

*Para qualquer* operação de criação, atualização ou exclusão, o registro de auditoria deve conter EntityType, EntityId, Action, UserId, UserEmail, OldValues, NewValues e CreatedAt, e deve ser gravado atomicamente com a operação original.

**Validates: Requirements 12.1**

### Property 31: Consulta de auditoria com filtros e paginação

*Para qualquer* combinação de filtros (data, tipo de entidade, usuário), os registros de auditoria retornados devem satisfazer todos os filtros, estar ordenados por CreatedAt decrescente, com paginação de 20 registros por página.

**Validates: Requirements 12.3**

### Property 32: Códigos HTTP corretos na API REST

*Para qualquer* cenário de resposta da API (sucesso, validação, autenticação, autorização, recurso não encontrado, conflito, erro interno), o código HTTP retornado deve corresponder ao cenário (200, 201, 400, 401, 403, 404, 409, 500) acompanhado de corpo JSON com código e descrição.

**Validates: Requirements 13.4**

### Property 33: Requisição não autenticada retorna 401

*Para qualquer* endpoint protegido da API, uma requisição sem token de autenticação válido deve retornar código 401 com corpo JSON indicando falha de autenticação.

**Validates: Requirements 13.7**

### Property 34: Paginação da API respeita limite de 50 itens

*Para qualquer* endpoint de listagem da API (/api/products, /api/admin/users), a resposta deve conter no máximo 50 itens por página e incluir total de itens, página atual e total de páginas.

**Validates: Requirements 13.8**

### Property 35: Dados sensíveis nunca aparecem em logs

*Para qualquer* operação que envolva senhas, hashes de senha, tokens ou cookies, nenhuma entrada de log gerada durante o processamento deve conter esses valores.

**Validates: Requirements 16.3**

### Property 36: Serialização round-trip para DynamoDB

*Para qualquer* entidade válida do domínio (User, Product, StockMovement, AuditLog), serializar para o formato DynamoDB e desserializar de volta deve produzir um objeto equivalente ao original.

**Validates: Requirements 19.4**

---

## Error Handling

### Estratégia Global

| Camada | Mecanismo | Comportamento |
|--------|-----------|---------------|
| Middleware | `GlobalErrorHandlingMiddleware` | Captura exceções não tratadas, gera correlation ID (UUID v4) |
| Service Layer | `Result<T>` pattern | Retorna erros tipados sem lançar exceções para fluxos esperados |
| Infrastructure | Retry com exponential backoff | DynamoDB e S3 com 3 tentativas |
| Validation | FluentValidation ou DataAnnotations | Rejeita antes de processar |

### Fluxo de Erros

```mermaid
flowchart TD
    REQ[Requisição] --> MW[Correlation ID Middleware]
    MW --> AUTH[Authentication Check]
    AUTH -->|Não autenticado| R401[401 JSON/Redirect Login]
    AUTH -->|Autenticado| AUTHZ[Authorization Check]
    AUTHZ -->|Sem permissão| R403[403 /access-denied]
    AUTHZ -->|Permitido| VAL[Validation]
    VAL -->|Inválido| R400[400 Mensagens de Erro]
    VAL -->|Válido| SVC[Service Layer]
    SVC -->|Conflito| R409[409 Conflito]
    SVC -->|Não encontrado| R404[404 /not-found]
    SVC -->|Sucesso| R200[200/201 Resposta]
    SVC -->|Exceção| ERR[Error Handling Middleware]
    ERR -->|Página| ERRPAGE[/error + Correlation ID]
    ERR -->|AJAX| ERRJSON[JSON + Correlation ID]
```

### Comportamento por Ambiente

| Cenário | Development | Production |
|---------|-------------|------------|
| Exceção não tratada | Stack trace completo na página | Apenas correlation ID + mensagem genérica |
| Resposta AJAX/fetch | JSON com detalhes técnicos | JSON com correlation ID + mensagem genérica |
| Swagger | Habilitado em /swagger | Desabilitado |
| Nível de log | Debug | Information |

### Compensação de Falhas

| Operação | Falha | Compensação |
|----------|-------|-------------|
| Upload S3 + Criar produto | DynamoDB falha após upload | Remover imagem do S3 em até 30s |
| Operação + Auditoria | Auditoria falha | Reverter operação original |
| Data Protection key | Armazenamento indisponível | Bloquear inicialização da aplicação |

### Retry Policy (DynamoDB e S3)

```csharp
// Configuração recomendada
var retryPolicy = Policy
    .Handle<AmazonServiceException>(ex => ex.StatusCode == HttpStatusCode.ServiceUnavailable)
    .Or<AmazonServiceException>(ex => ex.StatusCode == HttpStatusCode.InternalServerError)
    .WaitAndRetryAsync(3, attempt => TimeSpan.FromMilliseconds(100 * Math.Pow(2, attempt)));
```

---

## Testing Strategy

### Abordagem Dual

O sistema utiliza uma abordagem dual de testes que combina:

1. **Testes Unitários (xUnit + Moq/NSubstitute):** Verificam cenários específicos, edge cases e condições de erro com exemplos concretos.
2. **Testes de Propriedade (FsCheck):** Verificam propriedades universais que devem valer para todas as entradas válidas, usando geração aleatória de dados.
3. **Testes de Integração (WebApplicationFactory):** Verificam o comportamento end-to-end dos endpoints com mocks de AWS.

### Biblioteca de Property-Based Testing

- **Biblioteca:** FsCheck (com integração FsCheck.Xunit)
- **Justificativa:** Biblioteca madura e bem integrada com xUnit no ecossistema .NET, suporta geradores customizados e shrinking automático.
- **Configuração:** Mínimo de 100 iterações por teste de propriedade.
- **Tag de cada teste:** `// Feature: product-manager-aws, Property {N}: {descrição}`

### Estrutura de Projetos de Teste

```
tests/
├── ProductManagerAws.UnitTests/
│   ├── Services/
│   │   ├── AuthenticationServiceTests.cs
│   │   ├── ProductServiceTests.cs
│   │   ├── StockMovementServiceTests.cs
│   │   ├── ImageServiceTests.cs
│   │   ├── UserManagementServiceTests.cs
│   │   ├── AuditServiceTests.cs
│   │   └── DashboardServiceTests.cs
│   ├── Properties/
│   │   ├── AuthenticationPropertyTests.cs
│   │   ├── ProductPropertyTests.cs
│   │   ├── StockMovementPropertyTests.cs
│   │   ├── ImageValidationPropertyTests.cs
│   │   ├── SearchPropertyTests.cs
│   │   ├── UserManagementPropertyTests.cs
│   │   ├── AuditPropertyTests.cs
│   │   ├── SerializationPropertyTests.cs
│   │   └── DashboardPropertyTests.cs
│   ├── Generators/
│   │   ├── ProductGenerators.cs
│   │   ├── UserGenerators.cs
│   │   ├── StockMovementGenerators.cs
│   │   └── AuditLogGenerators.cs
│   └── Validators/
│       ├── ProductValidatorTests.cs
│       └── UserValidatorTests.cs
├── ProductManagerAws.IntegrationTests/
│   ├── Api/
│   │   ├── ProductsApiTests.cs
│   │   ├── UsersApiTests.cs
│   │   └── HealthCheckTests.cs
│   ├── Authentication/
│   │   └── AuthFlowTests.cs
│   └── Infrastructure/
│       └── CustomWebApplicationFactory.cs
```

### Mocks e Isolamento

| Dependência | Mock/Fake | Biblioteca |
|-------------|-----------|------------|
| DynamoDB | In-memory fake repository | Custom implementation |
| S3 | In-memory fake storage | Custom implementation |
| CloudWatch | ILogger mock | Microsoft.Extensions.Logging.Abstractions |
| HttpContext | DefaultHttpContext | ASP.NET Core TestHost |

### Cobertura por Tipo de Teste

| Tipo | Foco | Exemplos |
|------|------|----------|
| Property Tests | Propriedades universais (Properties 1-36) | Round-trip serialização, validação para todos os inputs inválidos, invariantes de estoque |
| Unit Tests | Cenários específicos e edge cases | Primeiro admin criado, Swagger habilitado/desabilitado, imagem placeholder |
| Integration Tests | Fluxos end-to-end | Login completo, CRUD via API, health check com dependências |

### Configuração de Property Tests

```csharp
// Exemplo de configuração FsCheck
[Property(MaxTest = 100, Arbitrary = new[] { typeof(ProductArbitrary) })]
// Feature: product-manager-aws, Property 36: Serialização round-trip para DynamoDB
public Property Serialization_RoundTrip_Preserves_Product(Product product)
{
    var serialized = DynamoDbSerializer.Serialize(product);
    var deserialized = DynamoDbSerializer.Deserialize<Product>(serialized);
    return (deserialized == product).ToProperty();
}
```

### Critérios de Aceitação dos Testes

- Testes unitários executam sem conexão à internet
- Testes de propriedade rodam mínimo 100 iterações cada
- Testes de integração utilizam WebApplicationFactory com mocks de AWS
- Nenhum teste depende de ordem de execução
- Tempo total de execução dos testes unitários < 60 segundos

