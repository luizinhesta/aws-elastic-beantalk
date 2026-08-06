# Product Manager AWS

Sistema monolítico de controle de produtos desenvolvido em **ASP.NET Core .NET 8**, hospedado no **AWS Elastic Beanstalk** com Docker.

A aplicação integra páginas web (MVC/Razor), autenticação baseada em cookies, painel administrativo, API interna REST, acesso direto ao DynamoDB, upload de imagens para Amazon S3 e logs estruturados para CloudWatch.

## Arquitetura

```
┌──────────────────────────────────────────────────────────┐
│                    Elastic Beanstalk                       │
│  ┌────────────────────────────────────────────────────┐  │
│  │              Docker Container (.NET 8)              │  │
│  │                                                    │  │
│  │  ┌──────────┐  ┌───────────┐  ┌───────────────┐  │  │
│  │  │  MVC/    │  │  API REST │  │  Health Check │  │  │
│  │  │  Razor   │  │ /api/*    │  │  /health      │  │  │
│  │  └────┬─────┘  └─────┬─────┘  └───────────────┘  │  │
│  │       │               │                            │  │
│  │  ┌────▼───────────────▼────────────────────────┐  │  │
│  │  │          Camada de Serviços                  │  │  │
│  │  │  (Products, Stock, Users, Audit, Images)     │  │  │
│  │  └────────────────────┬────────────────────────┘  │  │
│  │                       │                            │  │
│  └───────────────────────┼────────────────────────────┘  │
└──────────────────────────┼────────────────────────────────┘
                           │
           ┌───────────────┼───────────────┐
           │               │               │
     ┌─────▼─────┐  ┌─────▼─────┐  ┌──────▼──────┐
     │  DynamoDB  │  │    S3     │  │  CloudWatch │
     │  (4 tab.) │  │  (bucket) │  │   (logs)    │
     └───────────┘  └───────────┘  └─────────────┘
```

### Tabelas DynamoDB

| Tabela | Partition Key | Sort Key | GSIs |
|--------|--------------|----------|------|
| {env}-ProductManager-Users | UserId | — | EmailNormalized-index |
| {env}-ProductManager-Products | ProductId | — | Sku-index, Name-index, Category-index |
| {env}-ProductManager-StockMovements | ProductId | CreatedAt#MovementId | — |
| {env}-ProductManager-AuditLogs | EntityType#EntityId | CreatedAt#AuditId | CreatedAt-index |

## Pré-requisitos

| Ferramenta | Versão mínima |
|------------|---------------|
| .NET SDK | 8.0 |
| Docker | 24.0 |
| AWS CLI | 2.x |

## Execução Local

### 1. Clonar o repositório

```bash
git clone <url-do-repositorio>
cd elastic-beanstalk
```

### 2. Configurar variáveis de ambiente

Copie o arquivo de exemplo e preencha os valores:

```bash
cp .env.example .env
```

Edite o `.env` conforme seu ambiente local.

### 3. Restaurar dependências e executar

```bash
dotnet restore
dotnet run --project src/ProductManagerAws.Web
```

A aplicação estará disponível em `https://localhost:5001` (ou `http://localhost:5000`).

### 4. Executar com Docker

```bash
docker build -t product-manager-aws .
docker run -p 8080:8080 --env-file .env product-manager-aws
```

A aplicação estará disponível em `http://localhost:8080`.

## Estrutura de Pastas

```
elastic-beanstalk/
├── src/
│   └── ProductManagerAws.Web/
│       ├── ApiControllers/       # Controllers da API REST
│       ├── Controllers/          # Controllers MVC (Razor)
│       ├── Extensions/           # Métodos de extensão para DI e logging
│       ├── Filters/              # Filtros customizados
│       ├── Infrastructure/
│       │   ├── Configuration/    # Configuração, seeding, Data Protection
│       │   ├── DynamoDb/         # Repositórios DynamoDB
│       │   └── Storage/          # Serviços de armazenamento S3
│       ├── Middleware/           # Middlewares (CorrelationId, GlobalError)
│       ├── Models/
│       │   ├── Entities/         # Entidades de domínio
│       │   ├── Enums/            # Enumerações
│       │   ├── Pagination/       # Modelos de paginação
│       │   ├── Requests/         # DTOs de entrada
│       │   └── ViewModels/       # ViewModels para Razor
│       ├── Services/             # Serviços de negócio
│       ├── Views/                # Views Razor
│       ├── wwwroot/              # Arquivos estáticos (CSS, JS)
│       └── Program.cs            # Entry point e configuração
├── tests/
│   ├── ProductManagerAws.UnitTests/         # Testes unitários e de propriedade
│   └── ProductManagerAws.IntegrationTests/  # Testes de integração
├── Dockerfile                    # Build multi-stage .NET 8
├── Dockerrun.aws.json           # Configuração Elastic Beanstalk
├── ProductManagerAws.sln        # Solução .NET
├── .env.example                 # Variáveis de ambiente (modelo)
├── IMPLANTACAO-AWS.md           # Guia de implantação na AWS
└── README.md                    # Este arquivo
```

## Comandos Disponíveis

| Comando | Descrição |
|---------|-----------|
| `dotnet restore` | Restaurar pacotes NuGet |
| `dotnet build` | Compilar a solução |
| `dotnet run --project src/ProductManagerAws.Web` | Executar a aplicação |
| `dotnet test` | Executar todos os testes |
| `dotnet test tests/ProductManagerAws.UnitTests` | Executar testes unitários |
| `dotnet test tests/ProductManagerAws.IntegrationTests` | Executar testes de integração |
| `docker build -t product-manager-aws .` | Construir imagem Docker |
| `docker run -p 8080:8080 --env-file .env product-manager-aws` | Executar container |

## Licença

Projeto privado — uso interno.
