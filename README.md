# Product Manager AWS

Sistema de gerenciamento de produtos desenvolvido em **ASP.NET Core .NET 8**, hospedado no **AWS Elastic Beanstalk** com Docker.

A aplicação integra páginas web (MVC/Razor), autenticação baseada em cookies, painel administrativo, API REST interna, DynamoDB como banco de dados, upload de imagens para S3 e logs estruturados para CloudWatch.

## Sobre o Projeto

Este projeto foi criado como **laboratório prático** para estudo e demonstração de implantação de aplicações na **Amazon Web Services (AWS)**, com foco nos seguintes serviços:

- **AWS Elastic Beanstalk** — Orquestração de deploy com Docker, auto scaling e load balancing
- **Amazon DynamoDB** — Banco de dados NoSQL serverless (4 tabelas com GSIs)
- **Amazon S3** — Armazenamento de imagens de produtos e chaves de Data Protection
- **AWS CloudWatch** — Logs estruturados em JSON para monitoramento
- **AWS Certificate Manager (ACM)** — Certificados SSL/TLS gratuitos
- **Amazon Route 53** — DNS e roteamento de tráfego
- **IAM** — Controle de acesso com roles e políticas customizadas

### Objetivo do Lab

O objetivo é demonstrar uma aplicação web completa em ambiente de produção na AWS, abordando:

1. **Containerização** — Build multi-stage com Docker para imagem otimizada de produção
2. **Infraestrutura como serviço** — Configuração de VPC, Load Balancer (ALB), Target Groups e Auto Scaling
3. **Banco de dados NoSQL** — Modelagem de tabelas DynamoDB com partition keys, sort keys e índices secundários globais (GSIs)
4. **Armazenamento de objetos** — Upload de imagens com URLs pré-assinadas (presigned URLs) para acesso seguro e temporário
5. **Segurança** — HTTPS obrigatório, cookies seguros, hashing de senhas com PBKDF2, auditoria completa de operações
6. **Observabilidade** — Logs estruturados em JSON com correlation ID para rastreamento de requisições
7. **Alta disponibilidade** — Múltiplas instâncias com Data Protection keys compartilhadas via S3 (sem sticky sessions)
8. **Deploy automatizado** — ZIP de deploy com script PowerShell que resolve problemas de compatibilidade Windows/Linux

### O que a aplicação faz

O **Product Manager AWS** é um sistema de gerenciamento de produtos com as seguintes funcionalidades:

- Cadastro, edição e exclusão lógica de produtos (qualquer tipo — eletrônicos, alimentos, roupas, etc.)
- Controle de estoque com movimentações de entrada e saída
- Upload de imagens dos produtos (JPG, PNG, WEBP até 5MB)
- Dashboard com indicadores em tempo real
- Gerenciamento de usuários com permissões (Admin e Viewer)
- Auditoria automática de todas as operações realizadas
- API REST para integração com sistemas externos
- Health checks para monitoramento (liveness e readiness)

### Stack Tecnológica

| Camada | Tecnologia |
|--------|-----------|
| Backend | ASP.NET Core 8 (C#) |
| Frontend | Razor Views + Bootstrap 5 |
| Banco de Dados | Amazon DynamoDB |
| Armazenamento | Amazon S3 |
| Hospedagem | AWS Elastic Beanstalk (Docker) |
| Proxy Reverso | Nginx |
| CI/CD | Deploy manual via ZIP (script PowerShell) |
| Monitoramento | AWS CloudWatch (logs JSON estruturados) |

## Arquitetura

```
┌──────────────────────────────────────────────────────────────┐
│                    Elastic Beanstalk                           │
│  ┌────────────────────────────────────────────────────────┐  │
│  │  Nginx (porta 80) → Docker Container .NET 8 (porta 8080)│  │
│  │                                                        │  │
│  │  ┌──────────┐  ┌───────────┐  ┌───────────────┐      │  │
│  │  │  MVC/    │  │  API REST │  │  Health Check │      │  │
│  │  │  Razor   │  │  /api/*   │  │  /health      │      │  │
│  │  └────┬─────┘  └─────┬─────┘  └───────────────┘      │  │
│  │       │               │                                │  │
│  │  ┌────▼───────────────▼──────────────────────────┐    │  │
│  │  │           Camada de Serviços                   │    │  │
│  │  │  (Products, Stock, Users, Audit, Dashboard)    │    │  │
│  │  └───────────────────┬───────────────────────────┘    │  │
│  └──────────────────────┼─────────────────────────────────┘  │
└─────────────────────────┼─────────────────────────────────────┘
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

## Funcionalidades

- **Autenticação** — Login com cookies, troca obrigatória de senha no primeiro acesso
- **Dashboard** — Visão geral com indicadores de produtos, estoque e movimentações
- **Produtos** — CRUD completo com upload de imagens para S3 (URLs pré-assinadas)
- **Estoque** — Movimentações de entrada/saída com histórico por produto
- **Usuários** — Gerenciamento de contas com roles (Admin/User)
- **Auditoria** — Log automático de todas as operações (criação, edição, exclusão)
- **API REST** — Endpoints em `/api/*` para integração externa
- **Health Checks** — `/health` (liveness) e `/health/ready` (readiness com verificação de dependências)
- **Data Protection** — Chaves compartilhadas via S3 para suporte a múltiplas instâncias

## Pré-requisitos

| Ferramenta | Versão mínima |
|------------|---------------|
| .NET SDK | 8.0 |
| Docker | 24.0 |
| AWS CLI | 2.x |
| PowerShell | 5.1+ (Windows) |

## Execução Local

### 1. Clonar o repositório

```bash
git clone <url-do-repositorio>
cd aws-elastic-beantalk
```

### 2. Configurar variáveis de ambiente

```bash
cp .env.example .env
```

Edite o `.env` com seus valores. Para desenvolvimento local, configure credenciais AWS (`AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`) ou use AWS CLI `aws configure`.

### 3. Executar com .NET

```bash
dotnet restore
dotnet run --project src/ProductManagerAws.Web
```

Disponível em `https://localhost:5001` ou `http://localhost:5000`.

### 4. Executar com Docker

```bash
docker build -t product-manager-aws .
docker run -p 8080:8080 --env-file .env product-manager-aws
```

Disponível em `http://localhost:8080`.

## Testes

```bash
# Todos os testes
dotnet test

# Apenas unitários
dotnet test tests/ProductManagerAws.UnitTests

# Apenas integração
dotnet test tests/ProductManagerAws.IntegrationTests
```

## Deploy na AWS

Consulte o guia detalhado: **[IMPLANTACAO-AWS.md](./IMPLANTACAO-AWS.md)**

### Resumo rápido do deploy

1. Criar recursos AWS (DynamoDB, S3, IAM, EB)
2. Configurar variáveis de ambiente **via AWS CLI** (não pelo Console — há bug)
3. Criar ZIP com o script PowerShell (não usar `Compress-Archive`)
4. Upload do ZIP no Elastic Beanstalk
5. Configurar HTTPS (obrigatório — cookies exigem `Secure`)
6. Configurar DNS no Route 53

### Criar ZIP de deploy (Windows)

> ⚠️ **Não use `Compress-Archive`** — cria ZIPs com backslashes que Linux não extrai corretamente.

Use o script na raiz do repositório (detalhes em IMPLANTACAO-AWS.md, seção 7):

```powershell
# Resumo — script completo no IMPLANTACAO-AWS.md
Add-Type -AssemblyName System.IO.Compression
# ... (usa System.IO.Compression com .Replace('\', '/'))
```

A estrutura do ZIP deve ser:
```
deploy.zip
├── Dockerfile
├── Dockerrun.aws.json
├── ProductManagerAws.sln
├── src/ProductManagerAws.Web/...
└── tests/...               ← OBRIGATÓRIO (referenciado no Dockerfile)
```

## Estrutura de Pastas

```
aws-elastic-beantalk/
├── src/
│   └── ProductManagerAws.Web/
│       ├── ApiControllers/       # Controllers da API REST
│       ├── Controllers/          # Controllers MVC (Razor)
│       ├── Extensions/           # Métodos de extensão para DI e logging
│       ├── Infrastructure/
│       │   ├── Configuration/    # Configuração, seeding, Data Protection (S3)
│       │   ├── DynamoDb/         # Repositórios DynamoDB
│       │   └── Storage/          # Serviços de armazenamento S3
│       ├── Middleware/           # CorrelationId, GlobalErrorHandling
│       ├── Models/
│       │   ├── Entities/         # Entidades de domínio
│       │   ├── Enums/            # Enumerações
│       │   ├── Pagination/       # Modelos de paginação
│       │   ├── Requests/         # DTOs de entrada
│       │   └── ViewModels/       # ViewModels para Razor
│       ├── Services/             # Serviços de negócio (Dashboard, etc.)
│       ├── Views/                # Views Razor
│       ├── wwwroot/              # Arquivos estáticos (CSS, JS)
│       └── Program.cs            # Entry point
├── tests/
│   ├── ProductManagerAws.UnitTests/
│   └── ProductManagerAws.IntegrationTests/
├── Dockerfile                    # Build multi-stage .NET 8
├── Dockerrun.aws.json           # Config EB (porta 8080→80)
├── ProductManagerAws.sln        # Solução .NET
├── docker-compose.yml           # Para desenvolvimento local
├── .env.example                 # Variáveis de ambiente (modelo)
├── api-requests.http            # Exemplos de requisições HTTP
├── IMPLANTACAO-AWS.md           # Guia completo de implantação
└── README.md                    # Este arquivo
```

## Notas Importantes

- **HTTPS obrigatório em produção** — A app usa `CookieSecurePolicy.Always`. Sem HTTPS, o login não funciona.
- **Target Group porta 80** — O ALB se comunica com o Nginx (porta 80), que faz proxy para o container (8080).
- **Variáveis via CLI** — O console legado do EB tem bug que não persiste variáveis. Use sempre AWS CLI.
- **ZIP com forward slashes** — Obrigatório para Linux extrair corretamente.

## Licença

Projeto privado — uso interno.
