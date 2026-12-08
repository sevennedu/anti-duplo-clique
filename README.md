# Anti Duplo Clique

Bloqueia os cliques duplos falsos de mouses com o botão gasto: quando você clica uma vez e o computador recebe dois cliques.

Funciona com qualquer mouse (com fio, 2.4G ou Bluetooth), de qualquer marca, porque age no Windows, não no mouse. Testado com um Attack Shark X5 com o botão esquerdo falhando.

- Ignora um novo clique do mesmo botão que chega logo depois de soltá-lo (30 a 100 ms, padrão 60 ms). Esse é o "repique" de uma chave gasta, rápido demais para ser um clique de verdade.
- O seu duplo clique normal leva mais de 100 ms entre os cliques, então continua funcionando.
- Escolha os botões protegidos: só o esquerdo, esquerdo e direito, ou todos (incluindo meio, voltar e avançar).
- Contador de cliques falsos bloqueados e uma área de teste no painel.
- Fica no ícone da bandeja; pode pausar a qualquer momento e iniciar com o Windows.
- Leve: um único `.exe` de ~32 KB, sem instalar nada além dele.

## Download e uso

1. Baixe o `AntiDuploClique.exe` na página de [Releases](../../releases/latest).
2. Abra o arquivo. O ícone de mouse verde aparece na bandeja.
3. Clique no ícone para abrir o painel. Clique na área de teste uma vez de cada vez: cada clique deve somar 1.
4. Se ainda aparecerem cliques duplos, aumente o tempo em **Ignorar cliques repetidos em menos de**.

O executável não tem assinatura digital, então o Windows SmartScreen pode avisar na primeira vez: clique em **Mais informações → Executar assim mesmo**. Se preferir, compile você mesmo (abaixo).

Requer Windows 10 ou 11 (usa o .NET Framework 4.8 que já vem no sistema).

## Limitações

- Se a chave falhar **enquanto você segura o botão** (arrastando algo), o arraste ainda pode soltar antes da hora. O programa resolve o clique duplo, não o arraste.
- Cliques gerados por programas (macros, automação) não são filtrados, só os do mouse físico.
- Alguns jogos e programas rodando como administrador podem não receber o filtro, a menos que este programa também seja aberto como administrador.

## Compilar a partir do código

Não precisa instalar nada: o script usa o compilador C# que já vem no Windows.

```powershell
powershell -ExecutionPolicy Bypass -File instalar.ps1
```

Ele compila, roda o autoteste (`AntiDuploClique.exe --teste`), instala em `%LOCALAPPDATA%\Programs\AntiDuploClique`, cria atalhos no Menu Iniciar e na Área de Trabalho e ativa o início com o Windows.

## Arquivos

- `Filtro.cs` – a regra que decide o que é clique falso, o gancho do mouse do Windows e as configurações (`config.ini`)
- `App.cs` – ícone da bandeja, painel e autoteste

## Licença

[MIT](LICENSE)
