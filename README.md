# Bateria do DualSense

Indicador de bateria para o DualSense padrão conectado ao Windows por USB ou Bluetooth. O ícone na bandeja mostra a faixa de carga e indica quando a leitura vem por Bluetooth. Durante o carregamento por USB, a barra de luz ao redor do touchpad fica laranja.

## Baixar e usar

1. Baixe [Bateria-DualSense.exe](https://github.com/lokinmodar/dualsense-battery-tray/releases/latest/download/Bateria-DualSense.exe).
2. Conecte o DualSense por USB ou pareie-o por Bluetooth nas Configurações do Windows. Abra o executável. Se o ícone estiver oculto, procure na seta perto do relógio e arraste-o para a bandeja.
3. Passe o mouse sobre o ícone para ver a faixa da bateria. Para encerrar, clique com o botão direito e escolha **Sair**.

O executável é portátil, sem instalador e sem assinatura digital. O aplicativo foi testado no Windows 11 de 64 bits com o DualSense padrão (ID `054C:0CE6`). A leitura usa o driver HID do Windows e acompanha a bateria em faixas de 10%, conforme o controle informa. Quando ambas as conexões estão disponíveis, a leitura por USB tem prioridade. Jogos que controlam a iluminação podem trocar a cor da barra.

O aplicativo solicita os relatórios completos do DualSense quando a conexão Bluetooth envia os relatórios básicos, que não incluem a bateria. Essa mudança de modo pode afetar jogos que dependem dos relatórios básicos durante a conexão atual.

Para abrir automaticamente ao entrar no Windows, pressione **Win + R**, digite `shell:startup` e coloque um atalho para o executável na pasta que abrir.

## Compilar

No PowerShell, a partir da pasta do repositório, use o compilador do .NET Framework incluído no Windows.

```powershell
New-Item -ItemType Directory -Path dist -Force | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /platform:x64 /unsafe /optimize+ /codepage:65001 /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /out:dist/Bateria-DualSense.exe DualSenseBattery.cs
if ($LASTEXITCODE -ne 0) { throw "A compilação falhou com código $LASTEXITCODE." }
```

A leitura da bateria e o comando da barra de luz usam o protocolo HID do DualSense. [Referência do protocolo no driver Linux](https://github.com/torvalds/linux/blob/master/drivers/hid/hid-playstation.c)
