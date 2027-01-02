# Ditado Estrelado

Jogo educativo de soletracao em LIBRAS, criado na disciplina de Visao
Computacional do Mestrado do Programa de Pos-Graduacao em Computacao
Aplicada (PPGCA) do Instituto Federal do Maranhao (IFMA) - Campus Monte
Castelo.

Tambem foi o Trabalho de Conclusao de Curso da Especializacao em
Desenvolvimento de Sistemas Computacionais do IFTO - Campus Araguatins.

Um objeto 3D aparece na tela (fruta, animal, veiculo ou comida) e o jogador
precisa soletrar o nome dele fazendo os sinais do alfabeto manual de LIBRAS
para a webcam. O jogo tem 4 fases com dificuldade crescente, sistema de
vidas, tempo por palavra e pontuacao.

## Baixar o jogo pronto

Os arquivos para Windows e Android estao na secao Releases deste
repositorio. No Windows, extraia o .zip inteiro e abra DitadoEstrelado.exe.
Para a melhor precisao, instale o Python 3 com mediapipe e opencv-python
(comando abaixo); sem eles o jogo usa o rastreador interno.

Tambem da para jogar no navegador, no computador ou no celular, sem instalar
nada. A imagem da camera e analisada no proprio aparelho e nao e enviada:

- https://ditado-estrelado.pages.dev
- https://marcusviniciussb.github.io/DitadoEstrelado-TCC-IFTO/JogoWeb/
  (mesmo jogo, hospedado neste repositorio)

A versao do navegador e uma adaptacao: as fases, as palavras, as regras e o
banco de sinais sao os mesmos, mas os objetos 3D aparecem como imagens, a
interface e mais simples e a procura da mao na camera tambem.

## Como executar o projeto no Unity

Requisitos:

- Unity 2022.3 LTS
- Python 3 com os pacotes mediapipe e opencv-python
  (instalar com: py -m pip install mediapipe opencv-python)

Passos:

1. Abra a pasta do projeto no Unity Hub
2. As frutas nao acompanham o codigo, pois a licenca e da Unity Asset Store.
   Obtenha la o pacote "Low Poly Fruit Pickups" (Rem Storms), importe-o e
   mova a pasta "Low Poly Fruits" para dentro de Assets/Resources. Sem ela,
   a fase das frutas nao mostra os objetos
3. Abra a cena Assets/Scenes/SampleScene.unity
4. Aperte Play. O rastreador de maos (Python) inicia sozinho em segundo
   plano. Se preferir, execute EXECUTAR_RASTREADOR.bat antes do Play.

Sem o Python instalado o jogo continua funcionando com um rastreador
interno mais simples (menor precisao).

Na engrenagem do menu inicial ficam as opcoes: orientacao da tela (celular
ou PC/tablet), tempo e vidas ligados ou desligados, e espelhamento da camera.

## Modos

- JOGAR: quatro fases (frutas, animais, transporte e comidas) com tempo,
  vidas e pontuacao
- APRENDA OS SINAIS: consulta do alfabeto, uma letra por vez, com uma
  mao 3D; nas letras com movimento a animacao e reproduzida em laco
- TREINAMENTO (protegido por senha): cadastro dos sinais

## Controles

- Os botoes funcionam por toque, mouse ou apontando o dedo por 3 segundos
- Espaco pula a palavra (custa 10 pontos), Tab pula a letra (custa 5),
  Backspace volta uma letra
- Setas esquerda/direita trocam de palavra sem custo (uso em demonstracoes)
- Modo treinamento (senha padrao: 1234): faca o sinal e pressione a tecla
  da letra para gravar; Shift + tecla apaga as amostras daquela letra.
  As letras H, J, K, W, X, Z e C-cedilha sao gravadas como movimento
  (1,3 segundos de gesto).

## Reconhecimento

O rastreamento usa o MediaPipe (Google) rodando localmente, sem internet.
A webcam e lida em 1280x720. Os 21 pontos da mao vao para o Unity por UDP
e a imagem, sem compressao, por TCP, ambos em 127.0.0.1.

A classificacao das letras estaticas usa kNN (k=5) sobre os pontos
normalizados por tamanho da mao, os angulos das articulacoes e as
distancias de contato entre os dedos, com uma regra propria para os dedos
cruzados do R. As letras com movimento sao comparadas por DTW (Dynamic Time
Warping) sobre janelas de 1,4 segundos e so valem com o caminho da mao
completo.

O arquivo RastreadorPython/importar_dataset.py permite enriquecer o banco
de sinais com fotos de datasets publicos de LIBRAS, para o jogo reconhecer
maos de outras pessoas.

## Estrutura

- Assets/*.cs           scripts do jogo (reconhecimento, interface, fases, audio)
- Assets/Resources/     modelos 3D usados nas fases
- Assets/MeuAlfabeto.asset  banco de sinais gravados
- RastreadorPython/     rastreador de maos, importador de dataset e avaliacao
  em base publica
- JogoWeb/              versao do jogo para o navegador; usa o reconhecedor e a
  camera de TesteWeb/
- TesteWeb/             pagina do teste de reconhecimento no navegador
  (https://marcusviniciussb.github.io/ditado-estrelado-teste/)
- TesteWeb/resultados/  resultado de cada tentativa do teste preliminar,
  sem o nome dos participantes

## Creditos

Autor: Marcus Vinicius Souza Batista Strabello

Coordenador: Prof. Dr. Daniel Lima Gomes Junior

Curso: Mestrado em Computacao Aplicada - PPGCA
(IFMA - Campus Monte Castelo)

TCC: Especializacao em Desenvolvimento de Sistemas
Computacionais (IFTO - Campus Araguatins), orientacao do
Prof. Me. Rogerio Pereira de Sousa

Modelos 3D: Quaternius e Kay Lousberg (licencas livres). Frutas: Low Poly
Fruit Pickups, de Rem Storms (Unity Asset Store, licenca propria da loja)
