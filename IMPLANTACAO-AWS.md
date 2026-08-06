# Implantação na AWS — Guia Detalhado Passo a Passo

Guia completo para implantação do **Product Manager AWS** utilizando o **Console AWS**. Cada seção descreve exatamente o que clicar, preencher e configurar.

---

## Pré-requisitos

Antes de começar, você precisa:

- Uma **conta AWS** ativa com permissões de administrador
- O **código-fonte** do projeto (este repositório)
- Um **domínio** ou estar disposto a usar o domínio padrão do Elastic Beanstalk
- **AWS CLI** instalado localmente (opcional, para deploy via linha de comando)

### Valores que você definirá

| Placeholder | Significado | Exemplo |
|-------------|-------------|---------|
| `{env}` | Ambiente (dev, staging, prod) | `prod` |
| `{region}` | Região AWS | `us-east-1` |
| `{account-id}` | ID da sua conta AWS (12 dígitos) | `123456789012` |
| `{bucket-name}` | Nome do bucket S3 | `prod-product-manager-aws-123456789012` |

---

## Sumário

1. [Criar Tabelas DynamoDB](#1-criar-tabelas-dynamodb)
2. [Criar Bucket S3](#2-criar-bucket-s3)
3. [Criar IAM Role e Política](#3-criar-iam-role-e-política)
4. [Criar Instance Profile](#4-criar-instance-profile)
5. [Criar Aplicação no Elastic Beanstalk](#5-criar-aplicação-no-elastic-beanstalk)
6. [Configurar Variáveis de Ambiente](#6-configurar-variáveis-de-ambiente)
7. [Fazer o Deploy](#7-fazer-o-deploy)
8. [Configurar HTTPS (Opcional)](#8-configurar-https-opcional)
9. [Verificação Pós-Implantação](#9-verificação-pós-implantação)
10. [Troubleshooting](#10-troubleshooting)

---

## 1. Criar Tabelas DynamoDB

### Como acessar

1. Abra o [Console AWS](https://console.aws.amazon.com/)
2. Na barra de pesquisa superior, digite **DynamoDB** e clique no serviço
3. No menu lateral esquerdo, clique em **Tables**
4. Clique no botão **Create table** (canto superior direito)

### 1.1 Tabela de Usuários

**Na tela "Create table":**

| Campo | Valor |
|-------|-------|
| Table name | `prod-ProductManager-Users` |
| Partition key | `UserId` → selecione tipo **String** |
| Sort key | Deixe **vazio** (não marque "Add sort key") |

**Configurações da tabela (Table settings):**
- Selecione **Customize settings**
- Table class: **DynamoDB Standard**
- Read/Write capacity settings: **On-demand**
- Encryption at rest: **Owned by Amazon DynamoDB** (padrão)

**Clique em "Create table".**

**Agora crie o GSI:**
1. Após a tabela ser criada, clique no nome dela na lista
2. Vá na aba **Indexes**
3. Clique em **Create index**
4. Preencha:
   - Partition key: `EmailNormalized` (String)
   - Sort key: deixe vazio
   - Index name: `EmailNormalized-index`
   - Attribute projections: **All**
5. Clique em **Create index**

---

### 1.2 Tabela de Produtos

**Volte para Tables > Create table:**

| Campo | Valor |
|-------|-------|
| Table name | `prod-ProductManager-Products` |
| Partition key | `ProductId` → tipo **String** |
| Sort key | Deixe vazio |

**Table settings:** On-demand (mesmo do anterior).

**Clique em "Create table".**

**Crie 3 GSIs (um por vez):**

Vá na tabela > aba **Indexes** > **Create index**:

**GSI 1:**
| Campo | Valor |
|-------|-------|
| Partition key | `Sku` (String) |
| Index name | `Sku-index` |
| Projections | All |

**GSI 2:**
| Campo | Valor |
|-------|-------|
| Partition key | `Name` (String) |
| Index name | `Name-index` |
| Projections | All |

**GSI 3:**
| Campo | Valor |
|-------|-------|
| Partition key | `Category` (String) |
| Index name | `Category-index` |
| Projections | All |

> ⚠️ Crie cada GSI separadamente. Aguarde o status "Active" antes de criar o próximo.

---

### 1.3 Tabela de Movimentações de Estoque

**Tables > Create table:**

| Campo | Valor |
|-------|-------|
| Table name | `prod-ProductManager-StockMovements` |
| Partition key | `ProductId` → tipo **String** |
| Sort key | ✅ Marque "Add sort key" → `CreatedAtMovementId` → tipo **String** |

**Table settings:** On-demand.

**Clique em "Create table".** Nenhum GSI necessário.

> O sort key usa o formato `2024-01-15T10:30:00.000Z#uuid-da-movimentacao`. Isso permite ordenação cronológica automática.

---

### 1.4 Tabela de Auditoria

**Tables > Create table:**

| Campo | Valor |
|-------|-------|
| Table name | `prod-ProductManager-AuditLogs` |
| Partition key | `EntityTypeEntityId` → tipo **String** |
| Sort key | ✅ `CreatedAtAuditId` → tipo **String** |

**Table settings:** On-demand.

**Clique em "Create table".**

**Crie o GSI:**
1. Tabela > aba **Indexes** > **Create index**
2. Preencha:
   - Partition key: `DatePartition` (String)
   - Sort key: `CreatedAt` (String)
   - Index name: `CreatedAt-index`
   - Projections: **All**
3. Clique em **Create index**

---

### Resumo das Tabelas Criadas

| Tabela | PK | SK | GSIs |
|--------|----|----|------|
| prod-ProductManager-Users | UserId | — | EmailNormalized-index |
| prod-ProductManager-Products | ProductId | — | Sku-index, Name-index, Category-index |
| prod-ProductManager-StockMovements | ProductId | CreatedAtMovementId | — |
| prod-ProductManager-AuditLogs | EntityTypeEntityId | CreatedAtAuditId | CreatedAt-index |

---

## 2. Criar Bucket S3

### Como acessar

1. Na barra de pesquisa do Console AWS, digite **S3** e clique no serviço
2. Clique em **Create bucket**

### Passo a passo na tela "Create bucket"

| Campo | Valor |
|-------|-------|
| Bucket name | `prod-product-manager-aws-123456789012` (substitua pelo seu account-id) |
| AWS Region | Selecione a mesma região das tabelas DynamoDB (ex: `US East (N. Virginia) us-east-1`) |

**Object Ownership:**
- Selecione **ACLs disabled (recommended)**

**Block Public Access settings for this bucket:**
- ✅ Marque **Block all public access** (todas as 4 opções marcadas)
- ✅ Marque o checkbox de confirmação "I acknowledge..."

**Bucket Versioning:**
- Selecione **Enable** (permite recuperar arquivos deletados acidentalmente)

**Default encryption:**
- Encryption type: **Server-side encryption with Amazon S3 managed keys (SSE-S3)**
- Bucket Key: **Enable**

**Clique em "Create bucket".**

> O bucket será privado. A aplicação usa URLs pré-assinadas para permitir o acesso temporário às imagens. As pastas `data-protection-keys/` e `products/` serão criadas automaticamente pela aplicação.

---

## 3. Criar IAM Role e Política

### 3.1 Criar a Política Customizada

1. Na barra de pesquisa, digite **IAM** e clique no serviço
2. No menu lateral, clique em **Policies**
3. Clique em **Create policy**
4. Selecione a aba **JSON** (canto superior direito do editor)
5. Apague o conteúdo padrão e cole o JSON abaixo:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "DynamoDBAccess",
      "Effect": "Allow",
      "Action": [
        "dynamodb:GetItem",
        "dynamodb:PutItem",
        "dynamodb:UpdateItem",
        "dynamodb:DeleteItem",
        "dynamodb:Query",
        "dynamodb:Scan",
        "dynamodb:BatchGetItem",
        "dynamodb:BatchWriteItem",
        "dynamodb:DescribeTable",
        "dynamodb:ListTables",
        "dynamodb:TransactWriteItems",
        "dynamodb:TransactGetItems",
        "dynamodb:ConditionCheckItem"
      ],
      "Resource": [
        "arn:aws:dynamodb:us-east-1:123456789012:table/prod-ProductManager-*",
        "arn:aws:dynamodb:us-east-1:123456789012:table/prod-ProductManager-*/index/*"
      ]
    },
    {
      "Sid": "S3Access",
      "Effect": "Allow",
      "Action": [
        "s3:GetObject",
        "s3:PutObject",
        "s3:DeleteObject",
        "s3:ListBucket",
        "s3:GetBucketLocation"
      ],
      "Resource": [
        "arn:aws:s3:::prod-product-manager-aws-123456789012",
        "arn:aws:s3:::prod-product-manager-aws-123456789012/*"
      ]
    },
    {
      "Sid": "CloudWatchLogs",
      "Effect": "Allow",
      "Action": [
        "logs:CreateLogGroup",
        "logs:CreateLogStream",
        "logs:PutLogEvents",
        "logs:DescribeLogGroups",
        "logs:DescribeLogStreams"
      ],
      "Resource": "arn:aws:logs:us-east-1:123456789012:log-group:/aws/elasticbeanstalk/*"
    }
  ]
}
```

> ⚠️ **IMPORTANTE:** Substitua `us-east-1` pela sua região, `123456789012` pelo seu Account ID, e `prod-product-manager-aws-123456789012` pelo nome real do seu bucket.

6. Clique em **Next**
7. Preencha:
   - Policy name: `ProductManagerAws-prod-Policy`
   - Description: `Permissões para a aplicação Product Manager AWS (DynamoDB, S3, CloudWatch)`
8. Clique em **Create policy**

---

### 3.2 Criar a IAM Role

1. No menu lateral do IAM, clique em **Roles**
2. Clique em **Create role**

**Step 1 — Select trusted entity:**
- Trusted entity type: **AWS service**
- Use case: **EC2**
- Clique em **Next**

**Step 2 — Add permissions:**
- Na barra de pesquisa, busque e marque:
  - ✅ `AWSElasticBeanstalkWebTier`
  - ✅ `AWSElasticBeanstalkMulticontainerDocker` (opcional, para futuro)
  - ✅ `ProductManagerAws-prod-Policy` (a política que você criou no passo anterior)
- Clique em **Next**

**Step 3 — Name, review and create:**
- Role name: `ProductManagerAws-prod-EC2-Role`
- Description: `Role para instâncias EC2 do Product Manager AWS`
- Clique em **Create role**

---

## 4. Criar Instance Profile

> O Elastic Beanstalk precisa de um **Instance Profile** associado à role. Se você criou a role pelo console, o Instance Profile é criado automaticamente com o mesmo nome. Verifique:

1. No IAM, vá em **Roles**
2. Pesquise `ProductManagerAws-prod-EC2-Role`
3. Clique nela e verifique se na seção **Instance profile ARN** aparece algo como:
   `arn:aws:iam::123456789012:instance-profile/ProductManagerAws-prod-EC2-Role`

Se sim, está pronto. Se não, crie via AWS CLI:

```bash
aws iam create-instance-profile --instance-profile-name ProductManagerAws-prod-EC2-Role
aws iam add-role-to-instance-profile --instance-profile-name ProductManagerAws-prod-EC2-Role --role-name ProductManagerAws-prod-EC2-Role
```

---

## 5. Criar Aplicação no Elastic Beanstalk

### Como acessar

1. Na barra de pesquisa, digite **Elastic Beanstalk** e clique no serviço
2. Clique em **Create application** (ou **Create environment** se já tiver aplicações)

### Step 1 — Configure environment

**Environment tier:**
- Selecione **Web server environment**

**Application information:**
| Campo | Valor |
|-------|-------|
| Application name | `ProductManagerAws` |
| Environment name | `ProductManagerAws-prod` (preenchido automaticamente) |

**Platform:**
| Campo | Valor |
|-------|-------|
| Platform | **Docker** |
| Platform branch | **Docker running on 64bit Amazon Linux 2023** |
| Platform version | Selecione a mais recente |

**Application code:**
- Selecione **Upload your code**
- Version label: `v1.0.0`
- Source: **Local file**
- Clique em **Choose file** e selecione o arquivo ZIP do deploy (veja seção 7)

**Presets:**
- Selecione **High availability** (para load balancer + múltiplas instâncias)

Clique em **Next**.

---

### Step 2 — Configure service access

| Campo | Valor |
|-------|-------|
| Service role | Selecione **Create and use new service role** ou use `aws-elasticbeanstalk-service-role` existente |
| EC2 key pair | Selecione um key pair existente (ou crie um novo) — para acesso SSH de emergência |
| EC2 instance profile | **ProductManagerAws-prod-EC2-Role** (a role que você criou) |

Clique em **Next**.

---

### Step 3 — Set up networking, database, and tags

**VPC:**
- Selecione a VPC padrão (ou uma VPC customizada)

**Instance settings:**
- Marque pelo menos **2 subnets** em zonas de disponibilidade diferentes (para alta disponibilidade)
- Public IP address: ✅ Ativado

**Database:**
- Não configure banco de dados aqui (usamos DynamoDB)

**Tags (opcional):**
| Key | Value |
|-----|-------|
| Environment | prod |
| Application | ProductManagerAws |

Clique em **Next**.

---

### Step 4 — Configure instance traffic and scaling

**Instances:**
| Campo | Valor |
|-------|-------|
| Root volume type | General Purpose 3 (gp3) |
| Size | 20 GB |
| Instance type | `t3.small` (mínimo recomendado) |

**Capacity:**
| Campo | Valor |
|-------|-------|
| Environment type | **Load balanced** |
| Min instances | 2 |
| Max instances | 4 |

**Scaling triggers (opcional):**
- Metric: CPUUtilization
- Upper threshold: 70%
- Lower threshold: 30%

**Load balancer type:**
- Selecione **Application Load Balancer**
- Dedicated: ✅

**Load balancer settings:**
- Visibility: **Public**

**Listeners:**
- Port 80 (HTTP) — já configurado por padrão
- (HTTPS será configurado depois, na seção 8)

**Processes (Health check):**
1. Clique no processo **default**
2. Configure:
   | Campo | Valor |
   |-------|-------|
   | Health check path | `/health` |
   | Port | 8080 |
   | Protocol | HTTP |
   | Interval | 15 segundos |
   | Healthy threshold | 3 |
   | Unhealthy threshold | 5 |

**Stickiness:**
- ❌ **Desabilitado** (aplicação stateless — Data Protection compartilhado via S3)

Clique em **Next**.

---

### Step 5 — Configure updates, monitoring, and logging

**Health reporting:**
- System: **Enhanced**

**Managed platform updates:**
- ✅ Enabled
- Update level: Minor and patch
- Window: Escolha horário de baixa demanda (ex: domingo 03:00 UTC)

**Rolling updates and deployments:**
| Campo | Valor |
|-------|-------|
| Deployment policy | **Rolling** |
| Batch size type | Percentage |
| Batch size | 50% |

**Platform software:**
- Proxy server: **Nginx** (padrão)
- Container options > Container port: **8080**

Clique em **Next**.

---

### Step 6 — Review

Revise todas as configurações e clique em **Submit**.

> ⏰ A criação do ambiente leva de 5 a 15 minutos. Aguarde o status ficar **Green (Ok)**.

---

## 6. Configurar Variáveis de Ambiente

### Como acessar

1. No Elastic Beanstalk, clique no ambiente **ProductManagerAws-prod**
2. No menu lateral, clique em **Configuration**
3. Na seção **Updates, monitoring, and logging**, clique em **Edit**
4. Role até **Environment properties**

### Variáveis obrigatórias

Adicione cada variável clicando em **Add environment property**:

| Name | Value | Descrição |
|------|-------|-----------|
| `AWS_REGION` | `us-east-1` | Região dos recursos AWS |
| `DYNAMODB_USERS_TABLE` | `prod-ProductManager-Users` | Nome exato da tabela de usuários |
| `DYNAMODB_PRODUCTS_TABLE` | `prod-ProductManager-Products` | Nome exato da tabela de produtos |
| `DYNAMODB_STOCK_TABLE` | `prod-ProductManager-StockMovements` | Nome exato da tabela de estoque |
| `DYNAMODB_AUDIT_TABLE` | `prod-ProductManager-AuditLogs` | Nome exato da tabela de auditoria |
| `S3_PRODUCTS_BUCKET` | `prod-product-manager-aws-123456789012` | Nome exato do bucket S3 |
| `INITIAL_ADMIN_NAME` | `Administrador` | Nome do primeiro admin |
| `INITIAL_ADMIN_EMAIL` | `admin@suaempresa.com` | Email do primeiro admin |
| `INITIAL_ADMIN_PASSWORD` | `SuaSenhaForte@2024!` | Senha temporária (será trocada no 1º login) |
| `ASPNETCORE_ENVIRONMENT` | `Production` | Ambiente da aplicação |

5. Clique em **Apply** no canto inferior direito

> ⚠️ O ambiente será reiniciado para aplicar as variáveis. Aguarde o status voltar a Green.

> 💡 Após a primeira execução com sucesso (admin criado), remova as variáveis `INITIAL_ADMIN_*` por segurança.

---

## 7. Fazer o Deploy

### Opção A: Upload via Console (mais simples)

**Preparar o arquivo ZIP:**

No seu computador, crie um ZIP contendo:

```
deploy.zip
├── Dockerfile
├── Dockerrun.aws.json
├── ProductManagerAws.sln
└── src/
    └── ProductManagerAws.Web/
        └── (todos os arquivos do projeto)
```

**Como criar o ZIP (Windows PowerShell):**

```powershell
# Na raiz do repositório:
Compress-Archive -Path Dockerfile, Dockerrun.aws.json, ProductManagerAws.sln, src -DestinationPath deploy.zip -Force
```

**Fazer o upload:**
1. No ambiente Elastic Beanstalk, clique em **Upload and deploy**
2. Clique em **Choose file** e selecione `deploy.zip`
3. Version label: `v1.0.0` (ou o número da versão)
4. Clique em **Deploy**

> ⏰ O deploy leva de 3 a 10 minutos.

---

### Opção B: Deploy via AWS CLI (recomendado para CI/CD)

```bash
# 1. Criar o ZIP
zip -r deploy.zip Dockerfile Dockerrun.aws.json ProductManagerAws.sln src/

# 2. Upload para S3 (bucket de artefatos do EB)
aws s3 cp deploy.zip s3://elasticbeanstalk-us-east-1-123456789012/deploy-v1.0.0.zip

# 3. Criar versão da aplicação
aws elasticbeanstalk create-application-version \
  --application-name ProductManagerAws \
  --version-label v1.0.0 \
  --source-bundle S3Bucket="elasticbeanstalk-us-east-1-123456789012",S3Key="deploy-v1.0.0.zip"

# 4. Atualizar o ambiente
aws elasticbeanstalk update-environment \
  --application-name ProductManagerAws \
  --environment-name ProductManagerAws-prod \
  --version-label v1.0.0
```

---

### Opção C: Deploy via EB CLI (mais prático para desenvolvimento)

```bash
# Instalar EB CLI
pip install awsebcli

# Inicializar (executar na raiz do repo)
eb init ProductManagerAws --platform docker --region us-east-1

# Deploy
eb deploy ProductManagerAws-prod
```

---

## 8. Configurar HTTPS (Opcional mas Recomendado)

### 8.1 Criar Certificado SSL no ACM

1. Pesquise **Certificate Manager** (ACM) no Console
2. Clique em **Request** (ou **Request a certificate**)
3. Selecione **Request a public certificate** > **Next**
4. Domain names: `seudominio.com` e `*.seudominio.com` (wildcard)
5. Validation method: **DNS validation**
6. Clique em **Request**
7. Na lista de certificados, clique no certificado pendente
8. Em "Domains", clique em **Create records in Route 53** (se usar Route 53) ou copie o CNAME para seu DNS
9. Aguarde o status mudar para **Issued** (pode levar até 30 minutos)

### 8.2 Adicionar Listener HTTPS no Load Balancer

1. Volte ao Elastic Beanstalk > seu ambiente > **Configuration**
2. Na seção **Instance traffic and scaling**, clique em **Edit**
3. Em **Listeners**, clique em **Add listener**:
   | Campo | Valor |
   |-------|-------|
   | Port | 443 |
   | Protocol | HTTPS |
   | SSL certificate | Selecione o certificado criado no ACM |
   | SSL policy | `ELBSecurityPolicy-TLS13-1-2-2021-06` (mais seguro) |
4. Clique em **Add**
5. Clique em **Apply**

### 8.3 Redirecionar HTTP para HTTPS (opcional)

No load balancer rules, configure uma regra para redirecionar porta 80 → 443:

1. Vá em **EC2** > **Load Balancers** > encontre o ALB do EB
2. Aba **Listeners** > selecione HTTP:80 > **Edit rules**
3. Remova a regra padrão e adicione:
   - Action: **Redirect to** HTTPS, port 443, status 301
4. Salve

---

## 9. Verificação Pós-Implantação

Após o deploy concluir com status Green, execute as verificações:

### 9.1 Health Check

```bash
# Liveness (deve retornar 200 em < 100ms)
curl https://seu-ambiente.us-east-1.elasticbeanstalk.com/health

# Resposta esperada:
# {"status":"healthy","application":"Product Manager AWS"}
```

```bash
# Readiness (verifica DynamoDB, S3, configurações)
curl https://seu-ambiente.us-east-1.elasticbeanstalk.com/health/ready

# Resposta esperada (tudo saudável):
# {"status":"healthy","checks":[{"component":"configuration","status":"healthy"},{"component":"dynamodb","status":"healthy"},{"component":"s3","status":"healthy"}]}
```

### 9.2 Login do Primeiro Administrador

1. Acesse `https://seu-ambiente.us-east-1.elasticbeanstalk.com/account/login`
2. Insira:
   - Email: o valor de `INITIAL_ADMIN_EMAIL` que você configurou
   - Senha: o valor de `INITIAL_ADMIN_PASSWORD` que você configurou
3. Você será redirecionado para a tela de **troca de senha** (obrigatória no primeiro acesso)
4. Defina uma nova senha segura (mínimo 8 caracteres)
5. Após trocar, você será redirecionado ao Dashboard

### 9.3 Verificar Dashboard

- Os indicadores devem mostrar "0" (nenhum produto cadastrado ainda)
- O menu deve exibir: Dashboard, Produtos, Estoque, Usuários, Auditoria

### 9.4 Verificar API

```bash
# Deve retornar 401 (não autenticado)
curl https://seu-ambiente.us-east-1.elasticbeanstalk.com/api/products

# Resposta esperada:
# Redirect para /account/login (ou 401 JSON)
```

### 9.5 Remover Variáveis do Admin Inicial

Após confirmar que o login funciona:
1. Elastic Beanstalk > Configuration > Environment properties
2. Remova: `INITIAL_ADMIN_NAME`, `INITIAL_ADMIN_EMAIL`, `INITIAL_ADMIN_PASSWORD`
3. Apply

---

## 10. Troubleshooting

### Ambiente fica Red/Degraded após deploy

**Ver logs:**
1. Elastic Beanstalk > ambiente > **Logs**
2. Clique em **Request logs** > **Last 100 lines**
3. Após gerar, clique em **Download**
4. Procure por linhas com `FATAL:` ou `ERROR`

**Causas comuns:**
| Sintoma | Causa provável | Solução |
|---------|---------------|---------|
| `FATAL: Required environment variables are missing` | Variáveis não configuradas | Adicione em Configuration > Environment properties |
| `FATAL: INITIAL_ADMIN_EMAIL value is not a valid email` | Email inválido | Corrija o formato do email |
| Container falha ao iniciar | Porta incorreta | Verifique que o container escuta na 8080 |
| Health check failing | Path errado | Configure `/health` como health check path |
| 503 no /health/ready | DynamoDB/S3 inacessível | Verifique a IAM Role e as permissões |

### Container não inicia

```bash
# Ver logs do Docker no EB
eb logs --all

# Ou no Console: Logs > Request logs > Full
```

### Erro de permissão DynamoDB/S3

Verifique:
1. A IAM Role está associada ao Instance Profile
2. O Instance Profile está configurado no ambiente EB
3. Os ARNs na política apontam para os recursos corretos (região, account-id, nomes de tabela/bucket)
4. O prefixo de ambiente no nome da tabela confere (ex: `prod-ProductManager-Users`)

### Cookies não funcionam entre instâncias

Verifique:
1. O bucket S3 está acessível (permissão `s3:GetObject`, `s3:PutObject`, `s3:ListBucket`)
2. A pasta `data-protection-keys/` está sendo criada no bucket
3. Sticky sessions está **desabilitado** no ALB (a aplicação é stateless via Data Protection compartilhado)

### Deploy falha com "Failed to deploy application"

1. Verifique se o ZIP contém o `Dockerfile` na raiz
2. Verifique se o `Dockerrun.aws.json` está na raiz do ZIP
3. Verifique se a estrutura de pastas está correta (`src/ProductManagerAws.Web/`)

---

## Resumo da Arquitetura Final

```
Internet
    │
    ▼
[Route 53 / DNS]  (opcional)
    │
    ▼
[Application Load Balancer]
    │  (sem sticky sessions)
    ├──────────────┐
    ▼              ▼
[EC2 Docker]   [EC2 Docker]    ← Auto Scaling (2-4 instâncias)
    │              │
    ├──────────────┤
    ▼              ▼
[DynamoDB]     [S3 Bucket]     [CloudWatch Logs]
 (4 tabelas)   (imagens +       (logs JSON)
                keys DP)
```

**Custos estimados (mínimo):**
- 2x t3.small: ~$30/mês
- DynamoDB On-demand: ~$5-20/mês (dependendo do uso)
- S3: ~$1/mês
- ALB: ~$16/mês
- **Total estimado: ~$50-70/mês**

---

## Checklist de Implantação

- [ ] 4 tabelas DynamoDB criadas com GSIs corretos
- [ ] Bucket S3 criado (privado, versionado)
- [ ] Política IAM criada com permissões corretas
- [ ] Role IAM criada e associada ao Instance Profile
- [ ] Ambiente Elastic Beanstalk criado com Docker
- [ ] Variáveis de ambiente configuradas (10 variáveis)
- [ ] Deploy realizado com sucesso (status Green)
- [ ] GET /health retorna 200
- [ ] GET /health/ready retorna 200 com todos healthy
- [ ] Login do primeiro admin funciona
- [ ] Senha trocada no primeiro acesso
- [ ] Variáveis INITIAL_ADMIN_* removidas
- [ ] HTTPS configurado (opcional)
