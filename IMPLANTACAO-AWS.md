# Implantação na AWS — Guia Completo Passo a Passo

Guia completo para implantação do **Product Manager AWS** no **AWS Elastic Beanstalk** com Docker.

![Arquitetura completa do projeto](./imagens/imagem26.png)

> ⚠️ Este guia incorpora correções de problemas reais encontrados durante o deploy. Siga cada etapa com atenção para evitar os mesmos erros.

---

## Pré-requisitos

- Uma **conta AWS** ativa com permissões de administrador
- O **código-fonte** do projeto (este repositório)
- **AWS CLI** instalado localmente
- **PowerShell** (Windows) para criação do ZIP de deploy
- Um **domínio** configurado no Route 53 (ex: `{domain}`)

### Valores de Referência

| Variável | Significado | Substitua por |
|----------|-------------|---------------|
| `{env}` | Ambiente | Prefixo do ambiente, como dev, qa ou prod |
| `{region}` | Região AWS | Região escolhida para o laboratório |
| `{account-id}` | ID da conta AWS | ID da conta onde os recursos serão criados |
| `{bucket-name}` | Nome do bucket S3 | Nome único escolhido para o bucket |
| `{domain}` | Domínio da aplicação | Domínio ou subdomínio da aplicação |

---

## Sumário

1. [Criar Tabelas DynamoDB](#1-criar-tabelas-dynamodb)
2. [Criar Bucket S3](#2-criar-bucket-s3)
3. [Criar IAM Role e Política](#3-criar-iam-role-e-política)
4. [Criar Instance Profile](#4-criar-instance-profile)
5. [Criar Aplicação no Elastic Beanstalk](#5-criar-aplicação-no-elastic-beanstalk)
6. [Configurar Variáveis de Ambiente (via AWS CLI)](#6-configurar-variáveis-de-ambiente-via-aws-cli)
7. [Criar o ZIP de Deploy (ATENÇÃO — Windows)](#7-criar-o-zip-de-deploy-atenção--windows)
8. [Fazer o Deploy](#8-fazer-o-deploy)
9. [Configurar HTTPS (OBRIGATÓRIO)](#9-configurar-https-obrigatório)
10. [Configurar DNS no Route 53](#10-configurar-dns-no-route-53)
11. [Verificação Pós-Implantação](#11-verificação-pós-implantação)
12. [Troubleshooting](#12-troubleshooting)

---

## ⚡ Problemas Conhecidos (Leia Antes de Começar)

| # | Problema | Impacto | Solução |
|---|----------|---------|---------|
| 1 | `Compress-Archive` do PowerShell usa barras invertidas (`\`) nos caminhos | Linux não extrai o ZIP corretamente | Usar script .NET com `System.IO.Compression` |
| 2 | `Compress-Archive` pode pular arquivos sem extensão (ex: `Dockerfile`) | Deploy falha pois não encontra o Dockerfile | Mesmo script .NET resolve |
| 3 | Pasta `tests/` não incluída no ZIP | `dotnet restore` falha no Dockerfile (referência a `.csproj` dos testes) | Incluir `tests/` no ZIP |
| 4 | Variáveis de ambiente via Console EB (legacy) não persistem | Aplicação inicia sem configuração | Usar AWS CLI (CloudShell) para setar variáveis |
| 5 | Target Group com porta 8080 | Health check falha (Nginx escuta na 80) | Target Group na porta **80** |
| 6 | Cookie `SecurePolicy.Always` sem HTTPS | Login não funciona (cookie não é enviado) | Configurar HTTPS **antes** de testar login |

---

## 1. Criar Tabelas DynamoDB

![Dados, armazenamento e observabilidade com DynamoDB, S3, CloudWatch e IAM](./imagens/imagem22.png)

### Como acessar

1. Abra o [Console AWS](https://console.aws.amazon.com/)
2. Na barra de pesquisa, digite **DynamoDB** e clique no serviço
3. No menu lateral, clique em **Tables**
4. Clique em **Create table**

### 1.1 Tabela de Usuários

| Campo | Valor |
|-------|-------|
| Table name | `{env}-ProductManager-Users` |
| Partition key | `UserId` (String) |
| Sort key | Deixe vazio |

**Table settings:** Customize settings → On-demand → Create table.

**GSI (após tabela criada):**
1. Clique na tabela > aba **Indexes** > **Create index**
2. Partition key: `EmailNormalized` (String)
3. Index name: `EmailNormalized-index`
4. Projections: **All**
5. Create index

---

### 1.2 Tabela de Produtos

| Campo | Valor |
|-------|-------|
| Table name | `{env}-ProductManager-Products` |
| Partition key | `ProductId` (String) |
| Sort key | Deixe vazio |

**Table settings:** On-demand → Create table.

**Crie 3 GSIs (um por vez, aguarde "Active" entre cada):**

| GSI | Partition Key | Index Name |
|-----|--------------|------------|
| 1 | `Sku` (String) | `Sku-index` |
| 2 | `Name` (String) | `Name-index` |
| 3 | `Category` (String) | `Category-index` |

Todos com Projections: **All**.

---

### 1.3 Tabela de Movimentações de Estoque

| Campo | Valor |
|-------|-------|
| Table name | `{env}-ProductManager-StockMovements` |
| Partition key | `ProductId` (String) |
| Sort key | `CreatedAtMovementId` (String) ✅ Marque "Add sort key" |

**Table settings:** On-demand → Create table. Nenhum GSI necessário.

> O sort key usa formato `2024-01-15T10:30:00.000Z#uuid` para ordenação cronológica automática.

---

### 1.4 Tabela de Auditoria

| Campo | Valor |
|-------|-------|
| Table name | `{env}-ProductManager-AuditLogs` |
| Partition key | `EntityTypeEntityId` (String) |
| Sort key | `CreatedAtAuditId` (String) ✅ |

**Table settings:** On-demand → Create table.

**GSI:**
1. Tabela > aba **Indexes** > **Create index**
2. Partition key: `DatePartition` (String)
3. Sort key: `CreatedAt` (String)
4. Index name: `CreatedAt-index`
5. Projections: **All**
6. Create index

---

### Resumo das Tabelas

| Tabela | PK | SK | GSIs |
|--------|----|----|------|
| {env}-ProductManager-Users | UserId | — | EmailNormalized-index |
| {env}-ProductManager-Products | ProductId | — | Sku-index, Name-index, Category-index |
| {env}-ProductManager-StockMovements | ProductId | CreatedAtMovementId | — |
| {env}-ProductManager-AuditLogs | EntityTypeEntityId | CreatedAtAuditId | CreatedAt-index |

---

## 2. Criar Bucket S3

### Como acessar

1. Pesquise **S3** no Console AWS
2. Clique em **Create bucket**

### Configuração

| Campo | Valor |
|-------|-------|
| Bucket name | `{bucket-name}` |
| AWS Region | `{region}` (mesma região das tabelas) |
| Object Ownership | ACLs disabled (recommended) |
| Block Public Access | ✅ Block **all** public access |
| Bucket Versioning | Enable |
| Encryption | SSE-S3 com Bucket Key habilitado |

Clique em **Create bucket**.

> O bucket é privado. A aplicação usa URLs pré-assinadas para acesso temporário às imagens. As pastas `data-protection-keys/` e `products/` serão criadas automaticamente.

![Bucket S3 com imagens de produtos](./imagens/imagem10.png)

---

## 3. Criar IAM Role e Política

### 3.1 Criar a Política Customizada

1. Pesquise **IAM** > menu lateral **Policies** > **Create policy**
2. Aba **JSON**, cole:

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
        "arn:aws:dynamodb:{region}:{account-id}:table/{env}-ProductManager-*",
        "arn:aws:dynamodb:{region}:{account-id}:table/{env}-ProductManager-*/index/*"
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
        "arn:aws:s3:::{bucket-name}",
        "arn:aws:s3:::{bucket-name}/*"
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
      "Resource": "arn:aws:logs:{region}:{account-id}:log-group:/aws/elasticbeanstalk/*"
    }
  ]
}
```

> ⚠️ Substitua `{region}` pela sua região e `{account-id}` pelo seu Account ID se forem diferentes.

3. Next > Policy name: `ProductManagerAws-{env}-Policy`
4. Create policy

![Política IAM do Product Manager com permissões para CloudWatch, DynamoDB e S3](./imagens/imagem6.png)

---

### 3.2 Criar a IAM Role

1. IAM > menu lateral **Roles** > **Create role**

**Step 1 — Trusted entity:**
- Type: **AWS service**
- Use case: **EC2**
- Next

**Step 2 — Permissions:**
Busque e marque:
- ✅ `AWSElasticBeanstalkWebTier`
- ✅ `AWSElasticBeanstalkMulticontainerDocker`
- ✅ `ProductManagerAws-{env}-Policy`
- Next

**Step 3 — Name:**
- Role name: `ProductManagerAws-{env}-EC2-Role`
- Create role

![IAM Role utilizada pelas instâncias EC2 do Elastic Beanstalk](./imagens/imagem5.png)

---

## 4. Criar Instance Profile

> Ao criar a role pelo console, o Instance Profile é criado automaticamente. Verifique:

1. IAM > Roles > pesquise `ProductManagerAws-{env}-EC2-Role`
2. Confirme que existe **Instance profile ARN**: `arn:aws:iam::{account-id}:instance-profile/ProductManagerAws-{env}-EC2-Role`

Se não existir, crie via AWS CLI:

```bash
aws iam create-instance-profile --instance-profile-name ProductManagerAws-{env}-EC2-Role
aws iam add-role-to-instance-profile \
  --instance-profile-name ProductManagerAws-{env}-EC2-Role \
  --role-name ProductManagerAws-{env}-EC2-Role
```

---

## 5. Criar Aplicação no Elastic Beanstalk

![Arquitetura do ambiente Elastic Beanstalk](./imagens/imagem20.png)

### Como acessar

1. Pesquise **Elastic Beanstalk** no Console
2. Clique em **Create application** (ou **Create environment**)

### Step 1 — Configure environment

| Campo | Valor |
|-------|-------|
| Environment tier | Web server environment |
| Application name | `ProductManagerAws` |
| Environment name | `ProductManagerAws-{env}` |
| Platform | **Docker** |
| Platform branch | Docker running on 64bit Amazon Linux 2023 |
| Platform version | Mais recente |
| Application code | Upload your code (selecione o ZIP — veja seção 7) |
| Presets | **High availability** |

Next.

### Step 2 — Configure service access

| Campo | Valor |
|-------|-------|
| Service role | `aws-elasticbeanstalk-service-role` (ou crie nova) |
| EC2 key pair | Selecione um existente (para SSH de emergência) |
| EC2 instance profile | **ProductManagerAws-{env}-EC2-Role** |

Next.

### Step 3 — Networking, database, and tags

- **VPC:** VPC padrão
- **Subnets:** Marque pelo menos 2 em AZs diferentes
- **Public IP:** ✅ Ativado
- **Database:** Não configure (usamos DynamoDB)
- **Tags:** `Environment={env}`, `Application=ProductManagerAws`

Next.

### Step 4 — Instance traffic and scaling

**Instances:**
| Campo | Valor |
|-------|-------|
| Root volume | gp3, 20 GB |
| Instance type | `t3.small` |

**Capacity:**
| Campo | Valor |
|-------|-------|
| Environment type | Load balanced |
| Min instances | 2 |
| Max instances | 4 |

**Load balancer:**
- Tipo: **Application Load Balancer** (Dedicated)
- Visibility: **Public**

**Listeners:**
- Port 80 (HTTP) — padrão
- (HTTPS será adicionado na seção 9)

---

### ⚠️ IMPORTANTE: Configuração do Health Check (Target Group)

> **ERRO COMUM:** O Target Group deve apontar para a porta **80** (Nginx), NÃO para 8080.
>
> O Elastic Beanstalk coloca um Nginx como reverse proxy na frente do container.
> O tráfego flui assim: ALB → porta 80 (Nginx na EC2) → porta 8080 (container Docker).

**Processes (clique no processo "default"):**

| Campo | Valor |
|-------|-------|
| Health check path | `/health` |
| Port | **80** |
| Protocol | **HTTP** |
| Interval | 15 segundos |
| Healthy threshold | 3 |
| Unhealthy threshold | 5 |

> ❌ **NÃO** use porta 8080 aqui. O ALB fala com o Nginx (porta 80), que encaminha para o container (8080).

**Stickiness:** ❌ Desabilitado (aplicação stateless via Data Protection no S3).

![Target Group do Elastic Beanstalk na porta 80 com destino saudável](./imagens/imagem9.png)

Next.

### Step 5 — Updates, monitoring, and logging

| Campo | Valor |
|-------|-------|
| Health reporting | Enhanced |
| Managed updates | Enabled (Minor and patch) |
| Deployment policy | Rolling (50%) |
| Proxy server | Nginx (padrão) |

Next.

### Step 6 — Review

Revise e clique em **Submit**.

> ⏰ A criação leva 5-15 minutos. O ambiente pode ficar Red inicialmente (variáveis de ambiente ainda não configuradas). Isso é esperado.

![Ambiente ProductManagerAws criado no Elastic Beanstalk](./imagens/imagem1.png)

![Instância EC2 criada para o ambiente Elastic Beanstalk](./imagens/imagem7.png)

---

## 6. Configurar Variáveis de Ambiente (via AWS CLI)

### ⚠️ POR QUE NÃO USAR O CONSOLE

> Existe um bug conhecido no console legado do Elastic Beanstalk onde as variáveis de ambiente configuradas via UI **não persistem** após aplicar. Você salva, o ambiente reinicia, mas as variáveis somem.
>
> **Solução:** Use o **AWS CLI** (pode ser via **CloudShell** no próprio Console AWS).

---

### Referência Completa de Variáveis

A tabela abaixo lista **todas** as variáveis de ambiente da aplicação, separadas por categoria:

#### Variáveis Obrigatórias (aplicação não inicia sem elas)

| Variável | Descrição | Exemplo |
|----------|-----------|---------|
| `AWS_REGION` | Região AWS onde os recursos foram criados | `{region}` |
| `DYNAMODB_USERS_TABLE` | Nome da tabela DynamoDB de usuários | `{env}-ProductManager-Users` |
| `DYNAMODB_PRODUCTS_TABLE` | Nome da tabela DynamoDB de produtos | `{env}-ProductManager-Products` |
| `DYNAMODB_STOCK_TABLE` | Nome da tabela DynamoDB de movimentações de estoque | `{env}-ProductManager-StockMovements` |
| `DYNAMODB_AUDIT_TABLE` | Nome da tabela DynamoDB de auditoria | `{env}-ProductManager-AuditLogs` |
| `S3_PRODUCTS_BUCKET` | Nome do bucket S3 (imagens + Data Protection keys) | `{bucket-name}` |

> ⚠️ Se qualquer uma destas variáveis estiver ausente, a aplicação falhará ao iniciar com a mensagem: `Required environment variables are missing or empty: ...`

#### Variáveis do Administrador Inicial (temporárias)

| Variável | Descrição | Exemplo |
|----------|-----------|---------|
| `INITIAL_ADMIN_NAME` | Nome completo do primeiro admin | `Administrador` |
| `INITIAL_ADMIN_EMAIL` | E-mail do primeiro admin (deve ser e-mail válido) | `admin@suaempresa.com` |
| `INITIAL_ADMIN_PASSWORD` | Senha temporária (troca obrigatória no primeiro login) | `SuaSenhaForte@2024!` |

> ⚠️ Estas variáveis são usadas **apenas na primeira execução** quando não existem usuários no banco. Após o primeiro login, devem ser **removidas** por segurança.

#### Variáveis de Configuração ASP.NET

| Variável | Descrição | Valores possíveis |
|----------|-----------|-------------------|
| `ASPNETCORE_ENVIRONMENT` | Define o ambiente da aplicação | `Production` (recomendado), `Development`, `Staging` |

> Em `Production`: Swagger desabilitado, logs nível Information, erros genéricos.
> Em `Development`: Swagger habilitado, logs nível Debug, erros detalhados.

---

### Passo a Passo: Configurar Variáveis via CloudShell

#### Passo 1 — Abrir o CloudShell

1. Acesse o [Console AWS](https://console.aws.amazon.com/)
2. No **canto superior direito** da barra de navegação, clique no ícone do **CloudShell** (parece um terminal `>_`)
3. Aguarde o terminal iniciar (pode levar alguns segundos na primeira vez)

#### Passo 2 — Preparar o comando

Copie o comando abaixo e **substitua os valores** conforme sua configuração:

- Substitua `ProductManagerAws-{env}` pelo nome do seu ambiente se for diferente
- Substitua `admin@suaempresa.com` pelo e-mail real do administrador
- Substitua `SuaSenhaForte@2024!` pela senha desejada (mínimo 8 caracteres)
- Substitua os nomes das tabelas se usou um prefixo diferente de `{env}-`
- Substitua o nome do bucket S3 pelo seu bucket real

#### Passo 3 — Executar o comando

Cole e execute no CloudShell:

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --option-settings \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=AWS_REGION,Value={region} \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=DYNAMODB_USERS_TABLE,Value={env}-ProductManager-Users \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=DYNAMODB_PRODUCTS_TABLE,Value={env}-ProductManager-Products \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=DYNAMODB_STOCK_TABLE,Value={env}-ProductManager-StockMovements \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=DYNAMODB_AUDIT_TABLE,Value={env}-ProductManager-AuditLogs \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=S3_PRODUCTS_BUCKET,Value={bucket-name} \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_NAME,Value=Administrador \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_EMAIL,Value=admin@suaempresa.com \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_PASSWORD,Value='SuaSenhaForte@2024!' \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=ASPNETCORE_ENVIRONMENT,Value=Production
```

> 💡 O comando retorna um JSON com as informações do ambiente. Isso significa que foi aceito. O ambiente será **reiniciado automaticamente** para aplicar as variáveis.

#### Passo 4 — Aguardar o ambiente reiniciar

- O ambiente mudará para status **Updating** (amarelo)
- Aguarde até voltar para **Ok** / **Green** (2-5 minutos)
- Você pode acompanhar em: Elastic Beanstalk > Environments > ProductManagerAws-{env}

#### Passo 5 — Verificar que as variáveis foram aplicadas

Execute no CloudShell:

```bash
aws elasticbeanstalk describe-configuration-settings \
  --application-name ProductManagerAws \
  --environment-name ProductManagerAws-{env} \
  --query "ConfigurationSettings[0].OptionSettings[?Namespace=='aws:elasticbeanstalk:application:environment'].[OptionName,Value]" \
  --output table
```

Você deve ver uma tabela com as 10 variáveis listadas. Se a tabela estiver vazia ou faltarem variáveis, re-execute o passo 3.

---

### Atualizar uma variável específica

Se precisar alterar apenas uma variável (ex: trocar a região ou corrigir o nome do bucket):

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --option-settings \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=NOME_DA_VARIAVEL,Value=novo-valor
```

Exemplo — alterar apenas o bucket:

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --option-settings \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=S3_PRODUCTS_BUCKET,Value={bucket-name}
```

---

### Remover variáveis do admin (OBRIGATÓRIO após primeiro login)

Após o primeiro login bem-sucedido e troca de senha, **remova** as variáveis do admin inicial por segurança:

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --options-to-remove \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_NAME \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_EMAIL \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_PASSWORD
```

> ⚠️ **Por que remover?** A senha do admin fica exposta como variável de ambiente. Qualquer pessoa com acesso ao Console AWS ou CLI poderia vê-la. Após o primeiro login a senha é trocada, mas a variável antiga permanece visível se não for removida.

---

### Troubleshooting de Variáveis

| Problema | Causa | Solução |
|----------|-------|---------|
| Variáveis somem após salvar pelo Console | Bug do console legado do EB | Use sempre o AWS CLI (este guia) |
| Erro `Required environment variables are missing` | Variáveis obrigatórias não configuradas | Execute o passo 3 novamente |
| Erro `INITIAL_ADMIN_EMAIL value is not a valid email` | Formato de e-mail inválido | Use um e-mail válido (ex: `admin@empresa.com`) |
| Ambiente fica Red após configurar | Outro erro não relacionado às variáveis | Verifique os logs: EB > Logs > Request logs |
| Comando retorna erro de permissão | Usuário IAM sem permissão no EB | Verifique se tem `elasticbeanstalk:UpdateEnvironment` |

---

## 7. Criar o ZIP de Deploy (ATENÇÃO — Windows)

### ❌ NÃO USE `Compress-Archive`

> **PROBLEMA CRÍTICO:** O cmdlet `Compress-Archive` do PowerShell cria ZIPs com separadores de caminho `\` (backslash). Quando o Elastic Beanstalk (Linux) extrai o ZIP, os caminhos ficam incorretos e o build falha.
>
> Além disso, `Compress-Archive` pode **silenciosamente pular** arquivos sem extensão como `Dockerfile`.

### ✅ Script Correto (usa System.IO.Compression com forward slashes)

Execute este script PowerShell **na raiz do repositório**:

```powershell
Add-Type -AssemblyName System.IO.Compression

$zipPath = "deploy.zip"
$rootPath = (Get-Location).Path

Remove-Item $zipPath -ErrorAction SilentlyContinue
$zipStream = [System.IO.File]::Create("$rootPath\$zipPath")
$zip = New-Object System.IO.Compression.ZipArchive($zipStream, [System.IO.Compression.ZipArchiveMode]::Create)

function Add-FileToZip($zip, $filePath, $entryName) {
    $entry = $zip.CreateEntry($entryName)
    $entryStream = $entry.Open()
    $fileStream = [System.IO.File]::OpenRead($filePath)
    $fileStream.CopyTo($entryStream)
    $fileStream.Close()
    $entryStream.Close()
}

# Arquivos na raiz
Add-FileToZip $zip "$rootPath\Dockerfile" "Dockerfile"
Add-FileToZip $zip "$rootPath\Dockerrun.aws.json" "Dockerrun.aws.json"
Add-FileToZip $zip "$rootPath\ProductManagerAws.sln" "ProductManagerAws.sln"

# Pasta src (código da aplicação)
Get-ChildItem "$rootPath\src" -Recurse -File | ForEach-Object {
    $relativePath = $_.FullName.Substring($rootPath.Length + 1).Replace('\', '/')
    Add-FileToZip $zip $_.FullName $relativePath
}

# Pasta tests (OBRIGATÓRIO - referenciada no Dockerfile)
Get-ChildItem "$rootPath\tests" -Recurse -File | ForEach-Object {
    $relativePath = $_.FullName.Substring($rootPath.Length + 1).Replace('\', '/')
    Add-FileToZip $zip $_.FullName $relativePath
}

$zip.Dispose()
$zipStream.Close()
Write-Host "deploy.zip criado com sucesso!"
```

### Por que a pasta `tests/` é obrigatória?

O `Dockerfile` contém estas linhas:

```dockerfile
COPY tests/ProductManagerAws.UnitTests/ProductManagerAws.UnitTests.csproj tests/ProductManagerAws.UnitTests/
COPY tests/ProductManagerAws.IntegrationTests/ProductManagerAws.IntegrationTests.csproj tests/ProductManagerAws.IntegrationTests/
```

Se `tests/` não estiver no ZIP, `dotnet restore` falhará porque o `.sln` referencia esses projetos.

### Estrutura Esperada do ZIP

```
deploy.zip
├── Dockerfile              (raiz)
├── Dockerrun.aws.json      (raiz)
├── ProductManagerAws.sln   (raiz)
├── src/
│   └── ProductManagerAws.Web/
│       ├── ProductManagerAws.Web.csproj
│       ├── Program.cs
│       └── ... (todos os arquivos)
└── tests/
    ├── ProductManagerAws.UnitTests/
    │   └── ... (todos os arquivos)
    └── ProductManagerAws.IntegrationTests/
        └── ... (todos os arquivos)
```

### Verificar o conteúdo do ZIP

```powershell
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead("$PWD\deploy.zip")
$zip.Entries | Select-Object FullName | Format-Table
$zip.Dispose()
```

Confirme que:
- ✅ Os caminhos usam `/` (forward slash)
- ✅ `Dockerfile` está na raiz
- ✅ `tests/` está presente
- ❌ Não deve ter `\` nos caminhos

---

## 8. Fazer o Deploy

### Opção A: Upload via Console

1. No Elastic Beanstalk, abra o ambiente **ProductManagerAws-{env}**
2. Clique em **Upload and deploy**
3. Selecione o `deploy.zip` criado na seção anterior
4. Version label: `v1.0.0`
5. Clique em **Deploy**

> ⏰ O deploy leva 3-10 minutos.

![Eventos do ambiente após atualização e deploy](./imagens/imagem2.png)

![Histórico de implantações do Elastic Beanstalk](./imagens/imagem4.png)

### Opção B: Deploy via AWS CLI (CloudShell)

```bash
# 1. Upload do ZIP para S3
aws s3 cp deploy.zip s3://elasticbeanstalk-{region}-{account-id}/deploy-v1.0.0.zip

# 2. Criar versão da aplicação
aws elasticbeanstalk create-application-version \
  --application-name ProductManagerAws \
  --version-label v1.0.0 \
  --source-bundle S3Bucket="elasticbeanstalk-{region}-{account-id}",S3Key="deploy-v1.0.0.zip"

# 3. Atualizar o ambiente
aws elasticbeanstalk update-environment \
  --application-name ProductManagerAws \
  --environment-name ProductManagerAws-{env} \
  --version-label v1.0.0
```

### Opção C: Deploy via EB CLI

```bash
pip install awsebcli
eb init ProductManagerAws --platform docker --region {region}
eb deploy ProductManagerAws-{env}
```

---

## 9. Configurar HTTPS (OBRIGATÓRIO)

![Fluxo de acesso com Route 53, ACM e Application Load Balancer](./imagens/imagem19.png)

### ⚠️ Por que HTTPS é obrigatório?

> A aplicação usa `CookieSecurePolicy.Always`, o que significa que cookies de autenticação **só são enviados em conexões HTTPS**. Sem HTTPS, o login **não funciona** — o cookie é setado mas o navegador não o envia de volta.
>
> **Alternativa temporária:** Se precisar testar sem HTTPS, altere no código `CookieSecurePolicy.Always` para `CookieSecurePolicy.SameAsRequest`. Mas isso **NÃO** é recomendado para produção.

### 9.1 Criar Certificado SSL no ACM

1. Pesquise **Certificate Manager** (ACM) no Console
2. Clique em **Request**
3. **Request a public certificate** > Next
4. Domain names:
   - `{domain}`
   - `*.{domain}` (wildcard)
5. Validation method: **DNS validation**
6. Request

**Validar o certificado:**
1. Clique no certificado pendente
2. Em "Domains", clique em **Create records in Route 53**
3. Aguarde status **Issued** (até 30 minutos)

### 9.2 Adicionar Listener HTTPS no Load Balancer

![Application Load Balancer antes da configuração do listener HTTPS](./imagens/imagem8.png)

1. Elastic Beanstalk > ambiente > **Configuration**
2. Seção **Instance traffic and scaling** > **Edit**
3. Em **Listeners** > **Add listener**:

| Campo | Valor |
|-------|-------|
| Port | 443 |
| Protocol | HTTPS |
| SSL certificate | Selecione o certificado `*.{domain}` |
| SSL policy | `ELBSecurityPolicy-TLS13-1-2-2021-06` |

4. Add > Apply

### 9.3 Redirecionar HTTP para HTTPS

1. Vá em **EC2** > **Load Balancers** > encontre o ALB do EB
2. Aba **Listeners** > HTTP:80 > **Edit rules**
3. Remova a regra padrão (forward) e adicione:
   - Action: **Redirect to** HTTPS, port 443, status 301
4. Salve

> Após esta configuração, todo tráfego HTTP será redirecionado para HTTPS automaticamente.

---

## 10. Configurar DNS no Route 53

### 10.1 Criar Hosted Zone (se ainda não existir)

1. Pesquise **Route 53** no Console
2. **Hosted zones** > **Create hosted zone**
3. Domain name: `{domain}`
4. Type: Public hosted zone
5. Create

### 10.2 Criar Registro para a Aplicação

1. Na hosted zone, clique em **Create record**
2. Configure:

| Campo | Valor |
|-------|-------|
| Record name | deixe vazio (para `{domain}`) ou use um subdomínio (ex: `app`) |
| Record type | **A** |
| Alias | ✅ Ativado |
| Route traffic to | **Alias to Application and Classic Load Balancer** |
| Region | US East (N. Virginia) |
| Load balancer | Selecione o ALB do ambiente EB |

3. Create record

> Aguarde a propagação DNS (geralmente 1-5 minutos para Route 53).

---

## 11. Verificação Pós-Implantação

![Funcionalidades da aplicação ASP.NET Core](./imagens/imagem21.png)

### 11.1 Health Check

```bash
# Liveness (deve retornar 200)
curl https://{domain}/health

# Resposta esperada:
# {"status":"healthy","application":"Product Manager AWS"}
```

```bash
# Readiness (verifica DynamoDB, S3, configurações)
curl https://{domain}/health/ready

# Resposta esperada:
# {"status":"healthy","checks":[{"component":"configuration","status":"healthy"},{"component":"dynamodb","status":"healthy"},{"component":"s3","status":"healthy"}]}
```

### 11.2 Login do Primeiro Administrador

> ⚠️ HTTPS deve estar configurado antes deste passo (por causa do `CookieSecurePolicy.Always`).

1. Acesse `https://{domain}/account/login`
2. Email: valor de `INITIAL_ADMIN_EMAIL`
3. Senha: valor de `INITIAL_ADMIN_PASSWORD`
4. Será redirecionado para **troca de senha** (obrigatória no primeiro acesso)
5. Defina nova senha (mínimo 8 caracteres)
6. Será redirecionado ao Dashboard

![Tela de login da aplicação para validação do acesso](./imagens/imagem11.png)

### 11.3 Verificar Dashboard

- Indicadores mostram "0" (nenhum produto cadastrado)
- Menu: Dashboard, Produtos, Estoque, Usuários, Auditoria

![Dashboard do Product Manager AWS após a implantação](./imagens/imagem13.png)

![Tela de produtos com imagens armazenadas no S3](./imagens/imagem14.png)

![Tela de movimentação de estoque](./imagens/imagem15.png)

![Tela de registros de auditoria](./imagens/imagem16.png)

![Tela de gestão de usuários](./imagens/imagem17.png)

### 11.4 Remover Variáveis do Admin Inicial

Após login bem-sucedido, execute via CloudShell:

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --options-to-remove \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_NAME \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_EMAIL \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=INITIAL_ADMIN_PASSWORD
```

---

## 12. Troubleshooting

### Problema: Deploy falha — "Failed to build Docker image"

**Causa provável:** ZIP criado com `Compress-Archive` (barras invertidas) ou sem pasta `tests/`.

**Solução:**
1. Verifique o conteúdo do ZIP (seção 7 — verificação)
2. Recrie usando o script .NET com `System.IO.Compression`
3. Confirme que `tests/` está incluído

---

### Problema: Ambiente fica Red/Degraded após deploy

**Ver logs:**
1. EB > ambiente > **Logs** > **Request logs** > **Last 100 lines**
2. Procure por `FATAL:` ou `ERROR`

![Tela de logs do ambiente Elastic Beanstalk](./imagens/imagem3.png)

**Causas comuns:**

| Sintoma | Causa | Solução |
|---------|-------|---------|
| `Required environment variables are missing` | Variáveis não configuradas | Use AWS CLI (seção 6) |
| Container crash loop | Variáveis via Console não persistiram | Re-configure via CLI |
| Health check failing 502/504 | Target Group na porta 8080 | Altere para porta **80** |
| `INITIAL_ADMIN_EMAIL value is not a valid email` | Email inválido | Corrija o valor |

---

### Problema: Health check retorna 502 Bad Gateway

**Causa:** O Target Group está apontando para porta 8080 diretamente, mas o health check deve passar pelo Nginx na porta 80.

**Solução:**
1. EC2 > Target Groups > selecione o TG do ambiente
2. Health checks > Edit:
   - Port: **80** (não 8080)
   - Path: `/health`
   - Protocol: HTTP
3. Save

Ou via EB Configuration:
1. EB > ambiente > Configuration > Instance traffic and scaling > Edit
2. Processes > default > Port: **80**
3. Apply

---

### Problema: Login não funciona (cookie não persiste)

**Causa:** `CookieSecurePolicy.Always` requer HTTPS. Sem HTTPS, o cookie é setado com flag `Secure` mas o navegador não o envia em requisições HTTP.

**Solução:**
1. Configure HTTPS (seção 9) — **solução correta**
2. Ou temporariamente altere no código para `CookieSecurePolicy.SameAsRequest` — **não recomendado para produção**

---

### Problema: Variáveis de ambiente desaparecem após "Apply" no Console

**Causa:** Bug do console legado do Elastic Beanstalk.

**Solução:** Sempre use AWS CLI para configurar variáveis:

```bash
aws elasticbeanstalk update-environment \
  --environment-name ProductManagerAws-{env} \
  --option-settings \
    Namespace=aws:elasticbeanstalk:application:environment,OptionName=VARIAVEL,Value=valor
```

Para verificar:

```bash
aws elasticbeanstalk describe-configuration-settings \
  --application-name ProductManagerAws \
  --environment-name ProductManagerAws-{env} \
  --query "ConfigurationSettings[0].OptionSettings[?Namespace=='aws:elasticbeanstalk:application:environment']" \
  --output table
```

---

### Problema: Erro de permissão DynamoDB/S3

Verifique:
1. A IAM Role `ProductManagerAws-{env}-EC2-Role` está no Instance Profile do ambiente
2. A política `ProductManagerAws-{env}-Policy` contém os ARNs corretos
3. Região e Account ID nos ARNs estão corretos
4. Prefixo `{env}-ProductManager-` confere com os nomes das tabelas

---

### Problema: Cookies não funcionam entre instâncias (logout inesperado)

**Causa:** Data Protection keys não compartilhadas entre instâncias.

**Verificação:**
1. Acesse o bucket S3 > pasta `data-protection-keys/`
2. Deve conter arquivos XML
3. Se vazia, verifique permissões S3 da role

**Stickiness deve estar DESABILITADA** — a aplicação compartilha keys via S3.

---

### Problema: DashboardService não encontrado (500 no Dashboard)

**Causa:** A implementação `DashboardService.cs` não existia (apenas a interface `IDashboardService`).

**Solução:** O arquivo `DashboardService.cs` já foi criado. Certifique-se de que está incluído no deploy (`src/ProductManagerAws.Web/Services/DashboardService.cs`).

---

## Resumo da Arquitetura

![Fluxo de processamento da solução](./imagens/imagem23.png)

```
Internet
    │
    ▼
[Route 53]  →  {domain}
    │
    ▼
[Application Load Balancer]
    │  HTTPS (443) + redirect HTTP→HTTPS
    │  Target Group porta 80
    │
    ├──────────────────┐
    ▼                  ▼
[EC2 + Nginx]      [EC2 + Nginx]      ← Auto Scaling (2-4)
    │ porta 80→8080    │ porta 80→8080
    ▼                  ▼
[Docker .NET 8]    [Docker .NET 8]
    │                  │
    ├──────────────────┤
    ▼                  ▼
┌─────────┐  ┌──────────────┐  ┌────────────┐
│ DynamoDB │  │ S3 Bucket    │  │ CloudWatch │
│ 4 tabelas│  │ imagens +    │  │ logs JSON  │
│          │  │ DP keys      │  │            │
└─────────┘  └──────────────┘  └────────────┘
```

**Fluxo de rede detalhado:**
```
Cliente → HTTPS:443 → ALB → HTTP:80 → Nginx (EC2) → HTTP:8080 → Container .NET
```

---

## Custos Estimados (mínimo)

| Recurso | Custo mensal |
|---------|-------------|
| 2x t3.small (EC2) | ~$30 |
| Application Load Balancer | ~$16 |
| DynamoDB On-demand | ~$5-20 |
| S3 | ~$1 |
| Route 53 hosted zone | ~$0.50 |
| ACM (certificado) | Gratuito |
| **Total estimado** | **~$50-70/mês** |

---

## Checklist de Implantação

![Recursos AWS utilizados no projeto](./imagens/imagem24.png)

![Benefícios da arquitetura implantada](./imagens/imagem25.png)

- [ ] 4 tabelas DynamoDB criadas com GSIs corretos
- [ ] Bucket S3 `{bucket-name}` criado (privado, versionado)
- [ ] Política IAM `ProductManagerAws-{env}-Policy` criada
- [ ] Role IAM `ProductManagerAws-{env}-EC2-Role` criada com Instance Profile
- [ ] Ambiente Elastic Beanstalk criado (Docker, Amazon Linux 2023)
- [ ] Target Group configurado na porta **80** com path `/health`
- [ ] Variáveis de ambiente configuradas **via AWS CLI** (10 variáveis)
- [ ] ZIP criado com script .NET (forward slashes, inclui `tests/`)
- [ ] Deploy realizado com sucesso (status Green)
- [ ] Certificado ACM emitido (`*.{domain}`)
- [ ] Listener HTTPS 443 adicionado ao ALB
- [ ] Redirect HTTP→HTTPS configurado
- [ ] DNS Route 53 apontando para o ALB
- [ ] GET /health retorna 200 via HTTPS
- [ ] Login do admin funciona via HTTPS
- [ ] Senha trocada no primeiro acesso
- [ ] Variáveis `INITIAL_ADMIN_*` removidas via CLI
