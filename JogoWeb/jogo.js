// Ditado Estrelado no navegador: as regras de Assets/GerenciadorDeJogo.cs com o
// reconhecimento e a camera da pagina de teste (pasta TesteWeb).
import { Reconhecedor, LETRAS, temMovimento } from "../TesteWeb/reconhecedor.js";
import { ligarSom, tocar, tocarMusica, pausarMusica } from "./som.js";

const FASES = [
  { nome: "FRUTAS", tempo: 25, palavras: ["MAÇA", "BANANA", "ABACATE", "LIMAO", "PERA", "PESSEGO", "MELANCIA", "MORANGO", "AMENDOIM", "CEREJA"] },
  { nome: "ANIMAIS", tempo: 20, palavras: ["VACA", "CAVALO", "LHAMA", "TOURO", "CERVO", "BURRO", "RAPOSA", "LOBO", "CACHORRO", "PORCO", "OVELHA", "ZEBRA"] },
  { nome: "TRANSPORTE", tempo: 15, palavras: ["ONIBUS", "TREM", "TAXI", "AMBULANCIA", "BICICLETA", "SEMAFORO"] },
  { nome: "COMIDAS", tempo: 10, palavras: ["PIZZA", "BOLO", "BISCOITO", "SORVETE", "ROSQUINHA", "HAMBURGUER", "REFRIGERANTE"] }
];
const PONTOS_PALAVRA = 10, CUSTO_LETRA = 5, CUSTO_PALAVRA = 10;
const VIDAS = 3, MAXIMO_VIDAS = 5, PONTOS_VIDA = 100;
const CELEBRAR = 2500, DESCANSO = 900, SEGURAR = 350, SEGURAR_CERTEZA = 175, CERTEZA = 3;
const APONTAR = 3000, PASSO = 100;

const $ = id => document.getElementById(id);
const arquivo = p => p.replaceAll("Ç", "C");
const imagem = p => "objetos/" + arquivo(p) + ".webp";
const guardar = (k, v) => { try { localStorage.setItem("ditado-estrelado-" + k, JSON.stringify(v)); } catch { /* segue na memoria */ } };
const lembrar = (k, padrao) => { try { return JSON.parse(localStorage.getItem("ditado-estrelado-" + k)) ?? padrao; } catch { return padrao; } };

const opcoes = { pressao: true, espelho: true, musica: true, ...lembrar("opcoes", {}) };
let recorde = lembrar("recorde", 0);
let camera, reconhecedor, tela = "menu", jogo = null, estudo = 0;
let candidata = null, candidataDesde = 0, livreEm = 0;

// ── Telas ───────────────────────────────────────────────────────────────────

function mostrar(nome) {
  tela = nome;
  for (const t of ["menu", "opcoes", "jogo", "estudo", "fim"]) $("tela-" + t).hidden = t !== nome;
  $("hud").hidden = nome !== "jogo";
  document.body.classList.toggle("no-menu", nome !== "jogo" && nome !== "estudo");
  limparCandidata();
  if (nome === "menu") {
    const parado = jogo && !jogo.fim;
    $("b-continuar").hidden = !parado;
    $("b-jogar").textContent = parado ? "RECOMEÇAR" : "JOGAR";
    $("recorde").hidden = !recorde;
    $("recorde").textContent = "RECORDE: " + recorde;
  }
  tocarMusica(nome === "jogo" ? jogo.fase : null);
}

function mostrarOpcoes() {
  $("o-pressao").textContent = "TEMPO E VIDAS: " + (opcoes.pressao ? "SIM" : "NÃO");
  $("o-espelho").textContent = "ESPELHAR CÂMERA: " + (opcoes.espelho ? "SIM" : "NÃO");
  $("o-musica").textContent = "MÚSICA: " + (opcoes.musica ? "SIM" : "NÃO");
  document.body.classList.toggle("espelhada", opcoes.espelho);
  pausarMusica(!opcoes.musica);
  guardar("opcoes", opcoes);
  desenharHud();
}

// Liga a camera na primeira vez, sempre depois de um clique da pessoa
let preparando = null;
async function preparar(botao) {
  ligarSom();
  pausarMusica(!opcoes.musica);
  if (camera?.rodando) return true;
  if (preparando) return false;
  const texto = botao.textContent;
  botao.textContent = "PREPARANDO A CÂMERA...";
  preparando = (async () => {
    if (!reconhecedor) {
      const r = await fetch("../TesteWeb/dados/banco.json");
      if (!r.ok) throw new Error("banco");
      reconhecedor = new Reconhecedor(await r.json());
    }
    const { Camera } = await import("../TesteWeb/camera.js");
    camera ??= new Camera($("camera"));
    await camera.abrir();
  })();
  try {
    await preparando;
    navigator.wakeLock?.request("screen").catch(() => {});
    $("dica").textContent = "Clique, toque ou aponte o dedo por 3 segundos.";
    return true;
  } catch (erro) {
    console.error(erro);
    $("dica").textContent = erro.name === "NotAllowedError" ? "A câmera foi bloqueada. Libere o acesso à câmera nas permissões do site e tente de novo."
      : erro.name === "NotFoundError" || erro.message === "sem-camera" ? "Nenhuma câmera foi encontrada neste navegador. Tente pelo Chrome ou Edge."
      : erro.name === "NotReadableError" ? "A câmera está em uso por outro programa. Feche-o e tente de novo."
      : "Não foi possível preparar o jogo. Confira a internet e tente de novo.";
    return false;
  } finally { preparando = null; botao.textContent = texto; }
}

// ── Partida ─────────────────────────────────────────────────────────────────

const embaralhar = v => {
  v = [...v];
  for (let i = v.length - 1; i > 0; i--) { const j = Math.floor(Math.random() * (i + 1)); [v[i], v[j]] = [v[j], v[i]]; }
  return v;
};
const palavra = () => jogo.lista[jogo.indice];

function iniciar() {
  jogo = { fase: 0, pontos: 0, vidas: VIDAS, proximaVida: PONTOS_VIDA, fim: false, celebrando: 0 };
  comecarFase();
  mostrar("jogo");
}

function comecarFase() {
  jogo.lista = embaralhar(FASES[jogo.fase].palavras);
  jogo.indice = 0;
  for (const p of jogo.lista) new Image().src = imagem(p);
  if (tela === "jogo") tocarMusica(jogo.fase);
  exibirPalavra();
  avisar("FASE " + (jogo.fase + 1) + ": " + FASES[jogo.fase].nome, 2500);
}

function exibirPalavra() {
  jogo.celebrando = 0;
  if (jogo.indice >= jogo.lista.length) {
    if (++jogo.fase >= FASES.length) { jogo.fase--; return terminar(true); }
    tocar("vitoria");
    return comecarFase();
  }
  jogo.letra = 0;
  jogo.tempo = FASES[jogo.fase].tempo;
  $("objeto").src = imagem(palavra());
  $("titulo-palavra").textContent = "PALAVRA: " + palavra();
  $("letras").style.setProperty("--ajuste", Math.min(1, 7 / palavra().length));
  limparCandidata();
  camera?.esquecerMovimento();
  desenharLetras();
  desenharHud();
}

function desenharLetras() {
  $("letras").className = "";
  $("letras").replaceChildren(...[...palavra()].map((l, i) => Object.assign(document.createElement("span"), {
    textContent: i < jogo.letra ? l : "\u00a0", className: i < jogo.letra ? "feita" : i === jogo.letra ? "atual" : "" })));
  $("letras").ariaLabel = palavra() + ", próxima letra: " + (palavra()[jogo.letra] ?? "nenhuma");
}

function desenharHud() {
  if (!jogo) return;
  $("pontos").textContent = jogo.pontos;
  $("vidas").hidden = $("tempo").hidden = !opcoes.pressao;
  $("vidas").textContent = "♥".repeat(jogo.vidas);
  $("vidas").ariaLabel = jogo.vidas + (jogo.vidas === 1 ? " vida" : " vidas");
  $("nome-fase").textContent = FASES[jogo.fase].nome;
  $("tempo").firstElementChild.textContent = Math.ceil(jogo.tempo);
  $("tempo").className = jogo.tempo <= 5 ? "pouco" : "";
}

function somar(valor) {
  jogo.pontos = Math.max(0, jogo.pontos + valor);
  while (jogo.pontos >= jogo.proximaVida) {
    jogo.proximaVida += PONTOS_VIDA;
    if (jogo.vidas < MAXIMO_VIDAS) { jogo.vidas++; tocar("vida"); if (opcoes.pressao) avisar("♥ VIDA EXTRA!", 2000); }
  }
}

function acertar() {
  jogo.letra++;
  livreEm = performance.now() + DESCANSO;
  camera.esquecerMovimento();
  clarao("certo");
  if (jogo.letra < palavra().length) { tocar("acerto"); desenharLetras(); return; }
  somar(PONTOS_PALAVRA);
  tocar("vitoria");
  jogo.celebrando = performance.now() + CELEBRAR;
  $("letras").replaceChildren(Object.assign(document.createElement("span"), { textContent: "MUITO BEM!" }));
  $("letras").style.setProperty("--ajuste", 0.8);
  $("letras").className = "festa";
  confetes(40);
  desenharHud();
}

function perderVida() {
  jogo.vidas--;
  clarao("errado");
  tocar("erro");
  if (jogo.vidas <= 0) return terminar(false);
  avisar("O tempo acabou. Você perdeu uma vida.", 2500);
  jogo.indice++;
  exibirPalavra();
}

function gastar(custo) {
  if (!jogo || jogo.fim || jogo.celebrando) return false;
  if (jogo.pontos < custo) {
    tocar("erro");
    avisar("Pontos insuficientes: custa " + custo + ".", 2000);
    const f = $("pontos").closest(".ficha");
    f.classList.remove("sem-saldo"); void f.offsetWidth; f.classList.add("sem-saldo");
    return false;
  }
  somar(-custo);
  tocar("clique");
  limparCandidata();
  camera.esquecerMovimento();
  return true;
}

function terminar(venceu) {
  jogo.fim = true;
  const novo = jogo.pontos > recorde;
  if (novo) { recorde = jogo.pontos; guardar("recorde", recorde); }
  $("f-titulo").textContent = venceu ? "VOCÊ VENCEU!" : "FIM DE JOGO";
  $("f-texto").textContent = jogo.pontos + " pontos" + (novo ? ". Novo recorde!" : ". Recorde: " + recorde);
  mostrar("fim");
  if (venceu) { tocar("final"); confetes(120); }
}

// ── Estudo ──────────────────────────────────────────────────────────────────

let acertoEstudo = false;
function exibirEstudo() {
  const l = LETRAS[estudo];
  acertoEstudo = false;
  $("e-letra").textContent = l;
  $("e-tipo").textContent = temMovimento(l) ? "sinal com movimento" : "sinal parado";
  $("e-sinal").src = "../TesteWeb/sinais/" + (l === "Ç" ? "CEDILHA" : l) + ".webp";
  $("e-sinal").alt = "Mão fazendo o sinal da letra " + l;
  $("e-conta").textContent = (estudo + 1) + " de " + LETRAS.length;
  document.querySelector(".modelo").classList.remove("certo");
  limparCandidata();
  camera.esquecerMovimento();
}
const andar = n => { tocar("clique"); estudo = (estudo + n + LETRAS.length) % LETRAS.length; exibirEstudo(); };

// ── Reconhecimento ──────────────────────────────────────────────────────────

function limparCandidata() {
  candidata = null;
  $("lida").textContent = "";
  $("progresso").style.width = "0";
}
const ler = l => temMovimento(l) ? reconhecedor.movimento(camera.janela, camera.rastro, camera.aspecto, l)
                                 : reconhecedor.parada(camera.pontos, camera.aspecto);

// O sinal valeu? A letra parada precisa ser vista sem interrupcao por um instante
function confere(esperada, agora) {
  const r = ler(esperada);
  if (temMovimento(esperada)) {
    $("lida").textContent = "MOV";
    $("progresso").style.width = r.parecida === esperada ? "60%" : "10%";
    return { certo: r.letra === esperada, falta: r.falta && r.parecida === esperada };
  }
  if (!r.letra) { limparCandidata(); return {}; }
  if (r.letra !== candidata) { candidata = r.letra; candidataDesde = agora; }
  const p = (agora - candidataDesde) / (r.distancia < CERTEZA ? SEGURAR_CERTEZA : SEGURAR);
  $("lida").textContent = r.letra;
  $("progresso").style.width = Math.min(100, 100 * p) + "%";
  return { certo: r.letra === esperada && p >= 1 };
}

let antes = performance.now();
function passo() {
  const agora = performance.now(), dt = Math.min(0.5, (agora - antes) / 1000);
  antes = agora;
  if (!camera?.rodando) return;
  const viva = agora - camera.ultimoQuadro < 1000, mao = viva && camera.maoVista && camera.pontos;
  apontar(mao, dt);

  if (tela === "jogo" && !jogo.fim) {
    if (jogo.celebrando) {
      if (agora >= jogo.celebrando) { jogo.indice++; exibirPalavra(); }
      return;
    }
    if (!viva) return avisar("A câmera parou. Confira se outro programa está usando.", 500);
    if (opcoes.pressao) {
      jogo.tempo -= dt;
      desenharHud();
      if (jogo.tempo <= 0) return perderVida();
    }
    if (!mao) { limparCandidata(); avisoFraco(camera.luz < 60 ? "A imagem está escura. Acenda uma luz à sua frente." : "Mostre a mão direita para a câmera."); return; }
    if (agora < livreEm) return limparCandidata();
    const { certo, falta } = confere(palavra()[jogo.letra], agora);
    avisoFraco(falta ? "A mão está certa. Faça o movimento completo." : "");
    if (certo) { limparCandidata(); acertar(); }
  } else if (tela === "estudo") {
    const l = LETRAS[estudo], { certo, falta } = mao ? confere(l, agora) : {};
    if (!mao) limparCandidata();
    if (certo && !acertoEstudo) { tocar("acerto"); acertoEstudo = agora; }
    else if (!certo && acertoEstudo && agora - acertoEstudo > 1500) { acertoEstudo = false; if (temMovimento(l)) camera.esquecerMovimento(); }
    document.querySelector(".modelo").classList.toggle("certo", !!acertoEstudo);
    $("e-aviso").textContent = acertoEstudo ? "MUITO BEM! VOCÊ FEZ O SINAL" : !mao ? "Mostre a mão direita para a câmera."
      : falta ? "A mão está certa. Faça o movimento completo." : "Imite o sinal da letra " + l + ".";
  }
}

// ── Botoes sem toque: apontar o indicador por 3 segundos ─────────────────────

let alvo = null, alvoHa = 0;
function apontar(mao, dt) {
  const d = $("dedo");
  if (!mao) { d.hidden = true; alvo = null; return; }
  // A camera cobre a tela inteira, cortada no centro
  const w = camera.tela.width, h = camera.tela.height, e = Math.max(innerWidth / w, innerHeight / h);
  let x = (camera.pontos[24] - 0.5) * w * e;
  if (opcoes.espelho) x = -x;
  x += innerWidth / 2;
  const y = (0.5 - camera.pontos[25]) * h * e + innerHeight / 2;
  const b = document.elementFromPoint(x, y)?.closest("button:not(:disabled)") ?? null;
  if (b !== alvo) { alvo = b; alvoHa = 0; } else if (b) alvoHa += dt * 1000;
  d.hidden = !b && (tela === "jogo" || tela === "estudo");
  d.style.transform = "translate(" + x + "px," + y + "px)";
  d.style.setProperty("--p", b ? Math.min(1, alvoHa / APONTAR) : 0);
  if (b && alvoHa >= APONTAR) { alvo = null; b.click(); }
}

// ── Efeitos ─────────────────────────────────────────────────────────────────

let avisoAte = 0;
function avisar(texto, ms) { $("aviso").textContent = texto; avisoAte = performance.now() + ms; }
function avisoFraco(texto) { if (performance.now() >= avisoAte && $("aviso").textContent !== texto) $("aviso").textContent = texto; }
function clarao(tipo) { const c = $("clarao"); c.className = ""; void c.offsetWidth; c.className = tipo; }
function confetes(n) {
  const cores = ["#ffd84d", "#19c37d", "#ff6b81", "#4db8ff", "#c98bff"];
  $("confetes").replaceChildren(...Array.from({ length: n }, (_, i) => {
    const c = document.createElement("i");
    c.style.cssText = "left:" + Math.random() * 100 + "%;background:" + cores[i % 5] + ";animation-delay:" + Math.random() * 0.8 + "s;--x:" + (Math.random() * 160 - 80) + "px";
    return c;
  }));
  setTimeout(() => $("confetes").replaceChildren(), 3600);
}

// ── Botoes ──────────────────────────────────────────────────────────────────

const aoClicar = (id, f) => { $(id).onclick = () => { if (id !== "b-letra" && id !== "b-palavra") tocar("clique"); f($(id)); }; };
aoClicar("b-jogar", async b => { if (await preparar(b)) iniciar(); });
aoClicar("b-continuar", async b => { if (await preparar(b)) mostrar("jogo"); });
aoClicar("b-aprender", async b => { if (await preparar(b)) { mostrar("estudo"); exibirEstudo(); } });
aoClicar("b-opcoes", () => mostrar("opcoes"));
aoClicar("b-fechar", () => mostrar("menu"));
aoClicar("o-pressao", () => { opcoes.pressao = !opcoes.pressao; mostrarOpcoes(); });
aoClicar("o-espelho", () => { opcoes.espelho = !opcoes.espelho; mostrarOpcoes(); });
aoClicar("o-musica", () => { opcoes.musica = !opcoes.musica; mostrarOpcoes(); });
aoClicar("b-menu", () => mostrar("menu"));
aoClicar("b-voltar", () => mostrar("menu"));
aoClicar("b-denovo", iniciar);
aoClicar("b-inicio", () => mostrar("menu"));
aoClicar("b-antes", () => andar(-1));
aoClicar("b-depois", () => andar(1));
aoClicar("b-letra", () => {
  if (!gastar(CUSTO_LETRA)) return;
  // Pular a ultima letra encerra a palavra sem dar os pontos dela
  if (++jogo.letra >= palavra().length) { jogo.indice++; exibirPalavra(); } else { desenharLetras(); desenharHud(); }
});
aoClicar("b-palavra", () => { if (gastar(CUSTO_PALAVRA)) { jogo.indice++; exibirPalavra(); } });

addEventListener("keydown", e => {
  if (e.key === "Escape" && (tela === "jogo" || tela === "estudo" || tela === "opcoes")) mostrar("menu");
  if (tela === "estudo" && e.key === "ArrowLeft") andar(-1);
  if (tela === "estudo" && e.key === "ArrowRight") andar(1);
});
// Pagina escondida: a partida espera no menu, sem perder nada
document.addEventListener("visibilitychange", () => { if (document.hidden && tela === "jogo") mostrar("menu"); });

mostrarOpcoes();
mostrar("menu");
setInterval(passo, PASSO);
