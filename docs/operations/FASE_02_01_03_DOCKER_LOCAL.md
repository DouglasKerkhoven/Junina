# Docker local descartável

Requisitos Linux x86-64, Docker, OpenSSL e SDK .NET 10. O script cria rede, volume, contêiner e senha aleatórios exclusivos. A porta é publicada somente em loopback. A imagem oficial é mcr.microsoft.com/mssql/server com digest sha256:0ec7739e1c5ec2f57861facbe1f2b74f1d3e147c7c97edf91eeea920c5944d9c, tag de origem 2022-CU23-ubuntu-22.04.

```sh
dotnet restore Junina.TenantPersistence.Tests/Junina.TenantPersistence.Tests.csproj
dotnet build Junina.TenantPersistence.Tests/Junina.TenantPersistence.Tests.csproj -c Release --no-restore
bash scripts/tenant-lab.sh
```

O script exige aceite da licença Developer para uso de laboratório. A senha temporária não é publicada. Não utilizar servidores ou volumes existentes. A rotina remove somente recursos que criou. São recomendados pelo menos 2 GB de RAM para SQL Server, além da memória do runner e dos testes.

A imagem pode exigir arquitetura x86-64. Não reutilizar bancos operacionais. A API não provisiona o banco e a conexão de laboratório deve apontar para banco dedicado JuninaTenantLab_ em loopback, com login sem privilégios administrativos.
