![Capa do projeto AWS Elastic Beanstalk](./imagens/imagem18.png)

# Deploy e Gerenciamento de Aplicações AWS — Elastic Beanstalk

Sistema de gerenciamento de produtos desenvolvido em **ASP.NET Core .NET 8**, executado em **Docker** e hospedado no **AWS Elastic Beanstalk**.

O projeto foi criado como um **laboratório prático de arquitetura e implantação na AWS**. A aplicação reúne páginas web MVC/Razor, autenticação, dashboard, gerenciamento de produtos e estoque, administração de usuários, auditoria, API REST, persistência no DynamoDB, armazenamento de imagens no S3 e observabilidade com CloudWatch.

> **Objetivo:** demonstrar, de ponta a ponta, como uma aplicação .NET containerizada pode ser publicada com HTTPS, balanceamento de carga, Auto Scaling, persistência serverless, armazenamento privado e monitoramento na AWS.

📘 **Guia detalhado de implantação:** [IMPLANTACAO-AWS.md](./IMPLANTACAO-AWS.md)


## Variáveis usadas na documentação

Para facilitar a reutilização do laboratório em outra conta ou ambiente, os valores específicos de infraestrutura são representados por variáveis:

| Variável | O que substituir |
|---|---|
| `{env}` | Nome ou prefixo do ambiente, como dev, qa ou prod |
| `{region}` | Região AWS escolhida para o laboratório |
| `{account-id}` | ID da conta AWS onde os recursos serão criados |
| `{bucket-name}` | Nome único do bucket S3 do projeto |
| `{domain}` | Domínio ou subdomínio utilizado pela aplicação |

> Os valores reais podem aparecer nos prints do laboratório, mas os comandos e exemplos da documentação utilizam as variáveis acima para permitir a reprodução em outro ambiente.

---

## Visão Geral da Arquitetura

A solução foi organizada em quatro blocos principais: **acesso seguro**, **execução no Elastic Beanstalk**, **aplicação ASP.NET Core** e **dados/observabilidade**.

![Arquitetura completa do Product Manager AWS](./imagens/imagem26.png)

### Fluxo resumido

1. O usuário acessa o domínio da aplicação.
2. O **Route 53** resolve o domínio e direciona o tráfego ao **Application Load Balancer**.
3. O **ACM** fornece o certificado SSL/TLS e a aplicação trabalha com **HTTPS obrigatório**.
4. O **ALB** distribui as requisições entre instâncias EC2 saudáveis do ambiente Elastic Beanstalk.
5. O **Nginx** recebe o tráfego na porta 80 e o encaminha ao container **.NET 8** na porta 8080.
6. A aplicação executa as regras de negócio e acessa **DynamoDB** e **S3** conforme necessário.
7. Os eventos e erros relevantes são registrados no **CloudWatch**.

![Fluxo de processamento da aplicação](./imagens/imagem23.png)

**Fluxo de rede:** `Cliente → HTTPS 443 → ALB → HTTP 80 → Nginx → HTTP 8080 → Container .NET 8`

---

## 1. Acesso, DNS e HTTPS

![Acesso, DNS e HTTPS](./imagens/imagem19.png)

A entrada pública da solução utiliza três componentes principais:

- **Amazon Route 53** — DNS e domínio da aplicação.
- **AWS Certificate Manager (ACM)** — certificado SSL/TLS.
- **Application Load Balancer (ALB)** — recebe HTTPS na porta 443 e distribui as requisições.
- **Redirect HTTP → HTTPS** — mantém o acesso à aplicação protegido.

O HTTPS é obrigatório em produção porque a autenticação utiliza `CookieSecurePolicy.Always`. Sem HTTPS, o navegador não devolve o cookie seguro e o login não funciona corretamente.

---

## 2. Elastic Beanstalk, EC2, Nginx e Docker

![Elastic Beanstalk, EC2, Nginx e Docker](./imagens/imagem20.png)

O **AWS Elastic Beanstalk** gerencia o ambiente de execução da aplicação e integra os componentes de infraestrutura necessários ao deploy.

### Configuração do ambiente

- Plataforma: **Docker em Amazon Linux 2023**.
- Aplicação: **ASP.NET Core .NET 8**.
- Proxy reverso: **Nginx**.
- Ambiente: **Load Balanced**.
- Auto Scaling: **2 a 4 instâncias**.
- Target Group: porta **80**.
- Container: porta interna **8080**.
- Health check principal: `/health`.
- Readiness check: `/health/ready`.
- Stickiness: desabilitada; as chaves de Data Protection são compartilhadas pelo S3.

### Caminho da requisição dentro do ambiente

`ALB → EC2/Nginx:80 → Docker/.NET:8080`

O Target Group deve apontar para a porta **80**, pois quem recebe a requisição na instância é o Nginx. O Nginx então encaminha o tráfego ao container na porta 8080.

---

## 3. Aplicação ASP.NET Core

![Aplicação ASP.NET Core e suas funcionalidades](./imagens/imagem21.png)

A aplicação utiliza **MVC/Razor** para as páginas web e mantém uma **API REST interna** para integração.

### Funcionalidades

- **Login e autenticação** — cookies seguros e troca obrigatória de senha no primeiro acesso.
- **Perfis de acesso** — administração por roles, com perfis administrativos e de consulta.
- **Dashboard** — indicadores de produtos, estoque e movimentações.
- **Produtos** — cadastro, consulta, edição, exclusão lógica e upload de imagens JPG, PNG ou WEBP de até 5 MB.
- **Estoque** — movimentações de entrada e saída com histórico por produto.
- **Usuários** — gerenciamento de contas, perfis e status.
- **Auditoria** — rastreabilidade automática das operações realizadas.
- **API REST** — endpoints em `/api/*` para integração externa.
- **Health Checks** — `/health` para liveness e `/health/ready` para verificação das dependências.
- **Data Protection** — chaves compartilhadas via S3 para suportar múltiplas instâncias sem sticky sessions.

### Camada de serviços

A lógica de negócio é organizada em serviços de **Products**, **Stock**, **Users**, **Audit** e **Dashboard**, separando as regras da aplicação dos controllers e do acesso aos dados.

---

## 4. Dados, Armazenamento, Segurança e Observabilidade

![Dados, armazenamento e observabilidade](./imagens/imagem22.png)

### Amazon DynamoDB

O DynamoDB é utilizado como banco NoSQL serverless para os dados do sistema.

| Tabela | Partition Key | Sort Key | GSIs |
|---|---|---|---|
| `{env}-ProductManager-Users` | `UserId` | — | `EmailNormalized-index` |
| `{env}-ProductManager-Products` | `ProductId` | — | `Sku-index`, `Name-index`, `Category-index` |
| `{env}-ProductManager-StockMovements` | `ProductId` | `CreatedAt#MovementId` | — |
| `{env}-ProductManager-AuditLogs` | `EntityType#EntityId` | `CreatedAt#AuditId` | `CreatedAt-index` |

### Amazon S3

O bucket S3 é **privado** e atende a duas finalidades:

- `products/` — imagens cadastradas nos produtos.
- `data-protection-keys/` — chaves compartilhadas do ASP.NET Core Data Protection.

As imagens são acessadas por **URLs pré-assinadas**, permitindo acesso temporário sem tornar o bucket público.

### AWS IAM

A instância utiliza uma **IAM Role** com acesso aos recursos necessários do DynamoDB, S3 e CloudWatch. Assim, a aplicação não precisa armazenar chaves AWS diretamente no código-fonte.

### Amazon CloudWatch

A aplicação produz **logs estruturados em JSON** e utiliza correlation ID para facilitar a rastreabilidade de requisições e erros.

---

## Recursos AWS Utilizados

![Recursos AWS utilizados no projeto](./imagens/imagem24.png)

| Recurso | Responsabilidade no projeto |
|---|---|
| Route 53 | DNS e domínio da aplicação |
| ACM | Certificado SSL/TLS |
| Elastic Beanstalk | Gerenciamento do ambiente e deploy |
| Application Load Balancer | Distribuição do tráfego HTTPS |
| EC2 | Capacidade computacional gerenciada pelo ambiente |
| Auto Scaling | Escala entre as instâncias configuradas |
| Docker | Empacotamento e execução da aplicação .NET 8 |
| Nginx | Proxy reverso entre o ALB e o container |
| DynamoDB | Persistência dos dados da aplicação |
| S3 | Imagens de produtos e Data Protection keys |
| IAM | Permissões de acesso entre a aplicação e os serviços AWS |
| CloudWatch | Logs e observabilidade |

---

## Benefícios da Arquitetura

![Benefícios da arquitetura](./imagens/imagem25.png)

- **Deploy simplificado** — o Elastic Beanstalk coordena grande parte da infraestrutura do ambiente.
- **Escalabilidade** — Auto Scaling permite trabalhar com múltiplas instâncias.
- **Alta disponibilidade** — o ALB distribui tráfego entre instâncias saudáveis e pode operar em múltiplas zonas de disponibilidade.
- **Segurança** — HTTPS, cookies seguros, IAM Role e bucket S3 privado.
- **Persistência** — DynamoDB para dados e S3 para arquivos e chaves compartilhadas.
- **Observabilidade** — CloudWatch centraliza logs e ajuda no diagnóstico do ambiente.
- **Aplicação stateless** — Data Protection keys compartilhadas permitem que requisições sejam atendidas por instâncias diferentes sem depender de sticky sessions.

---

## O que este Laboratório Demonstra

1. **Containerização** — build multi-stage com Docker para uma aplicação .NET 8.
2. **Plataforma gerenciada** — deploy utilizando AWS Elastic Beanstalk.
3. **Balanceamento e escala** — ALB e Auto Scaling trabalhando com múltiplas instâncias.
4. **Banco NoSQL** — modelagem de tabelas DynamoDB com partition keys, sort keys e GSIs.
5. **Armazenamento de objetos** — imagens privadas no S3 acessadas por URLs pré-assinadas.
6. **Segurança** — HTTPS, cookies seguros, hashing de senhas com PBKDF2 e permissões por IAM.
7. **Auditoria e rastreabilidade** — registro das operações da aplicação.
8. **Observabilidade** — logs JSON com correlation ID no CloudWatch.
9. **Alta disponibilidade** — múltiplas instâncias e Data Protection compartilhado no S3.
10. **Deploy por pacote** — ZIP preparado para compatibilidade entre Windows e Linux.

---

## Stack Tecnológica

| Camada | Tecnologia |
|---|---|
| Backend | ASP.NET Core 8 / C# |
| Frontend | Razor Views + Bootstrap 5 |
| API | ASP.NET Core REST `/api/*` |
| Banco de dados | Amazon DynamoDB |
| Armazenamento | Amazon S3 |
| Hospedagem | AWS Elastic Beanstalk |
| Runtime | Docker + .NET 8 |
| Proxy reverso | Nginx |
| Load Balancer | Application Load Balancer |
| DNS / HTTPS | Route 53 + ACM |
| Monitoramento | Amazon CloudWatch |
| Autorização AWS | IAM Role |
| Deploy | ZIP manual + script PowerShell |

---

## Estrutura do Projeto

```text
aws-elastic-beanstalk/
├── src/
│   └── ProductManagerAws.Web/
│       ├── ApiControllers/       # Controllers da API REST
│       ├── Controllers/          # Controllers MVC / Razor
│       ├── Extensions/           # Extensões para DI e logging
│       ├── Infrastructure/
│       │   ├── Configuration/    # Configuração, seeding e Data Protection
│       │   ├── DynamoDb/         # Repositórios DynamoDB
│       │   └── Storage/          # Serviços de armazenamento S3
│       ├── Middleware/           # CorrelationId e tratamento global de erros
│       ├── Models/
│       │   ├── Entities/
│       │   ├── Enums/
│       │   ├── Pagination/
│       │   ├── Requests/
│       │   └── ViewModels/
│       ├── Services/             # Serviços de negócio
│       ├── Views/                # Views Razor
│       ├── wwwroot/              # CSS, JavaScript e arquivos estáticos
│       └── Program.cs
├── tests/
│   ├── ProductManagerAws.UnitTests/
│   └── ProductManagerAws.IntegrationTests/
├── imagens/                      # Capa, arquitetura e registros visuais
├── Dockerfile                    # Build multi-stage .NET 8
├── Dockerrun.aws.json            # Configuração do Elastic Beanstalk
├── docker-compose.yml            # Execução local
├── ProductManagerAws.sln
├── .env.example                  # Modelo de variáveis de ambiente
├── api-requests.http             # Exemplos de requisições HTTP
├── IMPLANTACAO-AWS.md            # Guia completo de implantação
└── README.md
```

---

## Pré-requisitos

| Ferramenta | Versão mínima |
|---|---|
| .NET SDK | 8.0 |
| Docker | 24.0 |
| AWS CLI | 2.x |
| PowerShell | 5.1+ no Windows |

Para reproduzir a implantação também é necessário ter uma conta AWS com as permissões adequadas e os recursos descritos no guia de implantação.

---

## Execução Local

### 1. Clonar o repositório

```bash
git clone <url-do-repositorio>
cd aws-elastic-beanstalk
```

### 2. Configurar as variáveis de ambiente

```bash
cp .env.example .env
```

Edite o `.env` com os valores do ambiente. Para desenvolvimento local, configure as credenciais com `aws configure` ou, quando apropriado ao laboratório, pelas variáveis `AWS_ACCESS_KEY_ID` e `AWS_SECRET_ACCESS_KEY`.

### 3. Executar com .NET

```bash
dotnet restore
dotnet run --project src/ProductManagerAws.Web
```

A aplicação fica disponível em `https://localhost:5001` ou `http://localhost:5000`, conforme a configuração local.

### 4. Executar com Docker

```bash
docker build -t product-manager-aws .
docker run -p 8080:8080 --env-file .env product-manager-aws
```

A aplicação fica disponível em `http://localhost:8080`.

---

## Testes

```bash
# Todos os testes
dotnet test

# Apenas testes unitários
dotnet test tests/ProductManagerAws.UnitTests

# Apenas testes de integração
dotnet test tests/ProductManagerAws.IntegrationTests
```

---

## Deploy na AWS

O procedimento completo está documentado em **[IMPLANTACAO-AWS.md](./IMPLANTACAO-AWS.md)**.

### Resumo do deploy

1. Criar as quatro tabelas DynamoDB e seus GSIs.
2. Criar o bucket S3 privado.
3. Criar a IAM Role e as políticas necessárias.
4. Criar o ambiente Docker no Elastic Beanstalk.
5. Configurar as variáveis de ambiente via AWS CLI/CloudShell.
6. Gerar o pacote `deploy.zip` com o script PowerShell compatível com Linux.
7. Fazer upload e deploy da versão no Elastic Beanstalk.
8. Configurar o listener HTTPS com certificado ACM.
9. Configurar o redirecionamento HTTP → HTTPS.
10. Criar o registro DNS no Route 53 apontando para o ALB.
11. Validar `/health`, `/health/ready` e o login administrativo.

### Estrutura esperada do ZIP

```text
deploy.zip
├── Dockerfile
├── Dockerrun.aws.json
├── ProductManagerAws.sln
├── src/ProductManagerAws.Web/...
└── tests/...                     # Obrigatório: referenciado no Dockerfile
```

> **Importante no Windows:** não use `Compress-Archive` para este pacote. O guia de implantação contém o script baseado em `System.IO.Compression`, que grava os caminhos internos com `/` e inclui corretamente arquivos como `Dockerfile` e a pasta `tests/`.

---

## Pontos de Atenção

- **HTTPS é obrigatório em produção** por causa de `CookieSecurePolicy.Always`.
- **Target Group na porta 80**: o ALB conversa com o Nginx, que encaminha ao container na 8080.
- **Variáveis de ambiente do Elastic Beanstalk**: neste laboratório, a configuração é feita via AWS CLI/CloudShell porque o console legado apresentou problema de persistência durante os testes do projeto.
- **ZIP com `/` nos caminhos internos**: necessário para evitar problemas de extração no Linux.
- **Pasta `tests/` no pacote**: obrigatória porque o Dockerfile referencia os projetos de teste durante o restore.
- **Bucket S3 privado**: imagens de produtos são entregues por URLs pré-assinadas.
- **Sem sticky sessions**: as chaves de Data Protection são compartilhadas pelo S3.

---

## Diagrama Técnico em Texto

<details>
<summary>Visualizar diagrama completo da arquitetura</summary>

```text
╔══════════════════════════════════════════════════════════════════════════════╗
║                              INTERNET                                       ║
╚══════════════════════════════╤═══════════════════════════════════════════════╝
                               │
                               ▼
                 ┌─────────────────────────────┐
                 │       Amazon Route 53        │
                 │   DNS: {domain}              │
                 └──────────────┬──────────────┘
                                │
                                ▼
                 ┌─────────────────────────────┐
                 │   AWS Certificate Manager    │
                 │   (ACM) — SSL/TLS           │
                 └──────────────┬──────────────┘
                                │
                                ▼
┌───────────────────────────────────────────────────────────────────────────┐
│                    Application Load Balancer (ALB)                         │
│                                                                           │
│  • Listener HTTPS :443 → Target Group                                    │
│  • Listener HTTP  :80  → Redirect 301 → HTTPS                           │
│  • Health Check: GET /health (porta 80)                                  │
└───────────────────────────┬───────────────────────────────────────────────┘
                            │
          ┌─────────────────┼─────────────────┐
          │                                   │
          ▼                                   ▼
┌───────────────────────┐         ┌───────────────────────┐
│   EC2 — Instância 1   │         │   EC2 — Instância N   │
│                       │         │                       │
│  ┌─────────────────┐  │         │  ┌─────────────────┐  │
│  │  Nginx :80      │  │         │  │  Nginx :80      │  │
│  │  (proxy reverso)│  │         │  │  (proxy reverso)│  │
│  └────────┬────────┘  │         │  └────────┬────────┘  │
│           │            │         │           │            │
│           ▼            │         │           ▼            │
│  ┌─────────────────┐  │         │  ┌─────────────────┐  │
│  │  Docker         │  │         │  │  Docker         │  │
│  │  .NET 8 :8080   │  │         │  │  .NET 8 :8080   │  │
│  │                 │  │         │  │                 │  │
│  │ ┌─────────────┐│  │         │  │ ┌─────────────┐│  │
│  │ │ MVC/Razor   ││  │         │  │ │ MVC/Razor   ││  │
│  │ │ API REST    ││  │         │  │ │ API REST    ││  │
│  │ │ Services    ││  │         │  │ │ Services    ││  │
│  │ │ Middleware  ││  │         │  │ │ Middleware  ││  │
│  │ └─────────────┘│  │         │  │ └─────────────┘│  │
│  └─────────────────┘  │         │  └─────────────────┘  │
└───────────────────────┘         └───────────────────────┘
          │         Auto Scaling: 2–4 instâncias        │
          └─────────────────┬───────────────────────────┘
                            │
        ┌───────────────────┼───────────────────┐
        │                   │                   │
        ▼                   ▼                   ▼
┌───────────────┐  ┌────────────────┐  ┌────────────────┐
│ Amazon        │  │  Amazon S3     │  │ Amazon         │
│ DynamoDB      │  │                │  │ CloudWatch     │
│               │  │  ┌──────────┐  │  │                │
│ • Users       │  │  │products/ │  │  │ • Logs JSON    │
│ • Products    │  │  │  (imgs)  │  │  │ • Correlation  │
│ • Stock       │  │  ├──────────┤  │  │   ID           │
│   Movements   │  │  │data-     │  │  │ • Error        │
│ • AuditLogs   │  │  │protection│  │  │   tracking     │
│               │  │  │-keys/    │  │  │                │
│ 4 tabelas     │  │  └──────────┘  │  │                │
│ + 5 GSIs      │  │  Bucket privado│  │                │
└───────────────┘  └────────────────┘  └────────────────┘
        │                   │
        │                   │
        ▼                   ▼
┌──────────────────────────────────────┐
│           AWS IAM Role               │
│  ProductManagerAws-{env}-EC2-Role    │
│                                      │
│  Permissões:                         │
│  • DynamoDB (CRUD + Query + Scan)    │
│  • S3 (Get/Put/Delete + ListBucket)  │
│  • CloudWatch Logs (Create + Put)    │
└──────────────────────────────────────┘
```

</details>

---

## Documentação do Projeto

- **README.md** — visão geral, arquitetura, recursos e execução do projeto.
- **[IMPLANTACAO-AWS.md](./IMPLANTACAO-AWS.md)** — passo a passo completo para criar os recursos e implantar a aplicação na AWS.
- **`imagens/`** — capa, diagramas da arquitetura e registros visuais do laboratório.

---

## Licença

Projeto privado — uso interno.
