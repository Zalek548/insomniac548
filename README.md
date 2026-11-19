# Insomniac548

Pegadinha visual **inofensiva** em estilo GDI para Windows — um "screamer" de tela que imita o visual de um vírus de corrupção de tela, mas **não faz nada de ruim ao computador**.

## Como funciona (e por que é seguro)

- Ao iniciar, tira um **print da área de trabalho** e aplica todos os efeitos **sobre essa imagem**. O desktop real, arquivos, registro, MBR e boot **nunca são tocados**.
- Roda em uma janela de tela cheia. **Fecha sozinho em 180 segundos** e a tecla **`Esc`** fecha a qualquer momento (saída de segurança).
- Ao fechar, **não sobra nada** — era tudo desenho e som sobre uma captura de tela.

## Efeitos

- Corrosão / melt / ferrugem acumulando sobre o print
- Onda de distorção líquida (meltdown) com anéis concêntricos
- Corrupção em blocos (datamosh) e smears de "janela travada"
- Cubo 4D (tesseract) feito de X de erro, quicando com rastro invertido e corrosivo
- Enxame de X de erro em cacho
- Barras coloridas horizontais, scanlines/CRT, chuva "matrix", espiral, roda de cores
- Janelas de erro falsas em movimento (estilo Windows 10/11) com ícones próprios
- Tela azul (BSOD) falsa periódica
- Ícones de sistema desenhados em GDI (originais) flutuando pela tela
- Áudio de alarme/glitch/sirene + drone grave

## Arquivos

| Arquivo | Descrição |
|---|---|
| `GdiPrank.cs` | Programa principal (efeitos + janela) |
| `WinIcons.cs` | Ícones de sistema desenhados em GDI (originais) + logo da cruz |
| `IconPreview.cs` | Gera uma folha de preview dos ícones (`icons_preview.png`) |
| `MakeIcon.cs` | Gera o `insomniac.ico` multi-tamanho a partir da cruz |
| `insomniac.ico` | Ícone do executável |
| `build.ps1` | Compila tudo |

## Build

Precisa apenas do .NET Framework (já vem no Windows). No PowerShell:

```powershell
./build.ps1
```

Isso gera `insomniac.ico` e depois `Insomniac548.exe`.

## Aviso

- É uma **pegadinha**. Use apenas em computadores seus ou com permissão de quem vai usar. Avise a pessoa depois — não deixe ninguém achando que o PC quebrou de verdade.
- Como toma a tela e tem "nome de susto", o **SmartScreen/Defender** pode avisar na primeira execução. É esperado para um `.exe` novo sem assinatura; o código-fonte está todo aqui para comprovar que é inofensivo.
