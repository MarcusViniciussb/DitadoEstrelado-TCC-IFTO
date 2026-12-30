// Sons e musicas sintetizados, com as notas de Assets/GerenciadorDeAudio.cs
const DO = 523.25, RE = 587.33, MI = 659.25, SOL = 783.99, LA = 880, DO6 = 1046.5;
const do4 = 261.63, re4 = 293.66, mi4 = 329.63, sol4 = 392, la4 = 440;

const EFEITOS = {
  clique:  [[LA], 0.07, 0.05],
  acerto:  [[DO, SOL], 0.09, 0.18],
  vitoria: [[DO, MI, SOL, DO6], 0.12, 0.4],
  erro:    [[196, 130.81], 0.16, 0.2],
  vida:    [[MI, SOL, DO6], 0.08, 0.3],
  final:   [[DO, RE, MI, SOL, LA, DO6, 0, DO6, 0, DO6, 0, 0, SOL, LA, DO6], 0.16, 0.4]
};

// Uma por fase, cada vez mais agitada: [segundos por nota, melodia, baixo]
const MUSICAS = [
  [0.3, [DO,0,sol4,0,la4,0,sol4,0, mi4,0,sol4,0,la4,0,0,0, DO,0,RE,0,DO,0,la4,0, sol4,0,mi4,0,re4,0,0,0,
    mi4,sol4,la4,0,DO,0,la4,0, sol4,0,mi4,0,do4,0,0,0], [130.81, 98, 110, 98, 130.81, 98]],
  [0.24, [do4,mi4,sol4,DO,sol4,mi4,do4,0, re4,sol4,la4,RE,la4,sol4,re4,0, mi4,sol4,DO,MI,DO,sol4,mi4,0,
    do4,mi4,sol4,la4,DO,0,DO,0], [130.81, 110, 98, 130.81]],
  [0.17, [DO,DO,0,MI,0,DO,SOL,0, MI,0,DO,0,la4,la4,DO,0, RE,RE,0,MI,0,RE,DO,0, la4,0,sol4,0,la4,DO,0,0,
    MI,MI,0,SOL,0,MI,DO6,0, SOL,0,MI,0,RE,DO,0,0], [130.81, 130.81, 98, 110, 130.81, 98]],
  [0.2, [do4,DO,do4,DO,mi4,MI,0,0, re4,RE,re4,RE,sol4,SOL,0,0, la4,DO,RE,MI,RE,DO,la4,0,
    sol4,la4,sol4,mi4,do4,0,do4,0], [130.81, 110, 98, 130.81]]
];

let ctx, saida, musica = null, passo = 0, proxima = 0;

export function ligarSom() {
  if (!ctx) {
    ctx = new AudioContext();
    saida = ctx.createGain();
    saida.gain.value = 0.3;
    saida.connect(ctx.destination);
    setInterval(agendar, 200);
  }
  ctx.resume();
}

function nota(f, quando, dura, volume, destino) {
  if (!f) return;
  const g = ctx.createGain();
  g.connect(destino);
  g.gain.setValueAtTime(0, quando);
  g.gain.linearRampToValueAtTime(volume, quando + 0.008);
  g.gain.exponentialRampToValueAtTime(volume * 0.011, quando + dura);
  for (const [vezes, forca] of [[1, 1], [2, 0.3]]) {
    const o = ctx.createOscillator(), h = ctx.createGain();
    o.frequency.value = f * vezes; h.gain.value = forca;
    o.connect(h).connect(g); o.start(quando); o.stop(quando + dura);
  }
}

export function tocar(nome) {
  if (!ctx) return;
  const [notas, cada, cauda] = EFEITOS[nome];
  notas.forEach((f, i) => nota(f, ctx.currentTime + i * cada, cada + cauda, 0.22, ctx.destination));
}

export function tocarMusica(indice) {
  musica = indice === null ? null : MUSICAS[indice];
  passo = 0;
  if (ctx) proxima = ctx.currentTime + 0.1;
}
export const pausarMusica = parar => { if (saida) saida.gain.setTargetAtTime(parar ? 0 : 0.3, ctx.currentTime, 0.05); };

// Agenda meio segundo a frente: o relogio da pagina atrasa, o do som nao
function agendar() {
  if (!musica || ctx.state !== "running") return;
  const [cada, melodia, baixo] = musica, porBaixo = Math.floor(melodia.length / baixo.length);
  if (proxima < ctx.currentTime) proxima = ctx.currentTime + 0.05;
  while (proxima < ctx.currentTime + 0.5) {
    const i = passo % melodia.length;
    nota(melodia[i], proxima, cada * 3.2, 0.11, saida);
    if (i % porBaixo === 0 && baixo[i / porBaixo]) nota(baixo[i / porBaixo], proxima, cada * porBaixo * 0.9, 0.08, saida);
    passo++; proxima += cada;
  }
}
