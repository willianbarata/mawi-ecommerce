# Agente de impressão do PDV (`orbe-print-agent`)

Serviço que roda no computador ligado à impressora térmica do caixa. Ele busca na API os trabalhos do caixa
(cupom com QR da NFC-e de homologação, sangria/suprimento, fechamento, teste), converte em **ESC/POS**
(padrão Epson — Elgin, Bematech, Daruma, Tanca, Epson) e envia para a impressora. Vendas em dinheiro abrem a gaveta.

A empresa e o caixa vêm da **chave do agente** — nada de login de usuário no computador do caixa.

## Configurar
1. Painel → **Caixas (PDV)** → no caixa, **Agente de impressão** → **Gerar chave do agente** (aparece uma única vez).
2. Configure (arquivo `appsettings.json` ao lado do executável, variáveis `ORBE_Agent__...` ou argumentos `--Agent:...`):

| Chave | Exemplo | O que é |
|---|---|---|
| `Agent:ApiUrl` | `https://api.suaempresa.com.br` | Endereço da API |
| `Agent:AgentKey` | (a chave do painel) | Identifica empresa e caixa |
| `Agent:Printer:Kind` | `Network`, `File` ou `Console` | Como imprimir |
| `Agent:Printer:Host` / `Port` | `192.168.0.50` / `9100` | Impressora de rede (RAW) |
| `Agent:Printer:Path` | `\\localhost\TERMICA` ou `/dev/usb/lp0` | Impressora USB compartilhada no Windows / porta no Linux |

`Console` só mostra a prévia no log (demonstração sem impressora).

## Rodar
```powershell
dotnet run --project backend/agents/Orbe.PrintAgent -- --Agent:AgentKey=<chave>
```
Página de teste local (sem a API): `orbe-print-agent --test-page`.

### Como serviço do Windows
```powershell
dotnet publish backend/agents/Orbe.PrintAgent -c Release -r win-x64 --self-contained -o C:\OrbePrintAgent
```
```powershell
New-Service -Name OrbePrintAgent -DisplayName "Orbe Print Agent" -BinaryPathName "C:\OrbePrintAgent\orbe-print-agent.exe" -StartupType Automatic
```
No Linux, publique para `linux-x64` e crie uma unidade systemd com `Type=notify` (o agente já fala com o systemd).

## Comportamento
- Consulta a fila a cada 2 s; sem internet ou com a API fora, tenta de novo com intervalo crescente (até 30 s). A fila fica no servidor: nada se perde com o agente desligado.
- Impressora desligada/sem papel: o trabalho volta para a fila com o erro (3 tentativas; depois aparece como falha).

## Ainda não feito (F7-AG)
Instalador (MSI), pareamento por código no próprio agente, conexão em tempo real (SignalR) em vez de consulta, Bluetooth, logo no cupom, leitura de balança serial (Toledo/Filizola), atualização automática.
