# -*- coding: utf-8 -*-
"""Avaliacao do reconhecedor de letras paradas do Ditado Estrelado em uma base
publica (Passos et al., Mendeley Data, doi 10.17632/k4gs3bmx5k.5, CC BY 4.0).

Reproduz ReconhecedorLibras.ClassificarLetra (C#) com os valores da cena:
K=5, peso angulos 0.25, peso contatos 0.5, giro maximo 40 graus,
limite de seguranca 12, vantagem necessaria 0.95.

USO (Python 3.12 com mediapipe e numpy):
  py avaliar_base_publica.py ../Assets/MeuAlfabeto.asset hand_landmarker.task PASTA_DA_BASE PASTA_DE_SAIDA
  PASTA_DA_BASE tem uma subpasta por letra (A, B, C...), como no zip da Mendeley.
  SEM_AJUSTE=1 desliga o ajuste da foto quadrada para o quadro 4:3 do banco.
Saidas: resumo.json e um CSV por imagem (original e espelhada).
"""
import csv
import json
import math
import os
import re
import sys
from collections import Counter, defaultdict

import numpy as np
import mediapipe as mp
from mediapipe.tasks import python as mp_tasks
from mediapipe.tasks.python import vision

ASSET, MODELO, BASE, SAIDA = sys.argv[1:5]

LETRAS = list("ABCDEILORSUV")        # M, N (forma diferente em Libras) e W (dinamica) excluidas
K, P_ANG, P_CON = 5, 0.25, 0.5
GIRO_MAX = math.radians(40.0)
LIMITE, VANTAGEM = 12.0, 0.95

TRIOS = [(0,1,2),(1,2,3),(2,3,4),(0,5,6),(5,6,7),(6,7,8),(0,9,10),(9,10,11),(10,11,12),
         (0,13,14),(13,14,15),(14,15,16),(0,17,18),(17,18,19),(18,19,20)]
ABERTURA = [(1,5),(5,9),(9,13),(13,17)]
CONTATOS = [(4,8),(4,12),(4,16),(4,20),(8,12),(12,16),(16,20),(4,5),(4,9),(4,13),(4,17),
            (8,5),(12,9),(16,13),(20,17)]


def angulo(v1, v2):
    # Vector3.Angle do Unity: 0 quando algum vetor e nulo; graus -> radianos
    d = math.sqrt(float(v1 @ v1) * float(v2 @ v2))
    if d < 1e-15:
        return 0.0
    return math.acos(max(-1.0, min(1.0, float(v1 @ v2) / d)))


def endireitar(rel):
    ex, ey = rel[9, 0], rel[9, 1]
    if ex * ex + ey * ey < 1e-10:
        return rel
    desvio = max(-GIRO_MAX, min(GIRO_MAX, math.atan2(ex, ey)))
    co, se = math.cos(desvio), math.sin(desvio)
    out = rel.copy()
    out[:, 0] = rel[:, 0] * co - rel[:, 1] * se
    out[:, 1] = rel[:, 0] * se + rel[:, 1] * co
    return out


def normalizar(rel):
    t = float(np.linalg.norm(rel[9]))
    return rel / (t if t >= 1e-4 else 1.0)


def caracteristicas(pontos):
    rel = pontos - pontos[0]
    pos = normalizar(endireitar(rel))
    ang = [angulo(pontos[a] - pontos[b], pontos[c] - pontos[b]) for a, b, c in TRIOS]
    ang += [angulo(pontos[a] - pontos[0], pontos[b] - pontos[0]) for a, b in ABERTURA]
    con = [float(np.linalg.norm(pos[a] - pos[b])) for a, b in CONTATOS]
    return pos, np.array(ang), np.array(con)


def carregar_banco(caminho):
    texto = open(caminho, encoding="utf-8").read()
    estaticas = texto.split("  sinaisDinamicos:")[0]
    amostras = []
    for bloco in re.split(r"\n  - nome: ", estaticas)[1:]:
        nome = bloco.split("\n", 1)[0].strip()
        pts = re.findall(r"\{x: ([-\deE.+]+), y: ([-\deE.+]+), z: ([-\deE.+]+)\}", bloco)
        if len(pts) >= 21:
            amostras.append((nome, np.array(pts[:21], dtype=np.float64)))
    return amostras


def classificar(feat, banco):
    pos, ang, con = feat
    cand = []
    for nome, (bp, ba, bc) in banco:
        d = (np.linalg.norm(pos - bp, axis=1).sum() + P_ANG * np.abs(ang - ba).sum()
             + P_CON * np.abs(con - bc).sum())
        cand.append((float(d), nome))
    cand.sort(key=lambda c: c[0])
    forca, melhor = {}, {}
    for d, nome in cand[:min(K, len(cand))]:
        forca[nome] = forca.get(nome, 0.0) + 1.0 / (d + 0.5)
        melhor.setdefault(nome, d)
    venc = max(forca.items(), key=lambda kv: kv[1])[0]   # empate: a primeira inserida
    dv = melhor[venc]
    rival = next((d for d, n in cand if n != venc), float("inf"))
    aceita = dv < LIMITE and dv < VANTAGEM * rival
    return venc, dv, rival, aceita


def mao_lado(rel):
    """Sinal do produto vetorial (indicador x minimo) visto da camera."""
    a, b = rel[5], rel[17]
    return 1 if a[0] * b[1] - a[1] * b[0] > 0 else -1


def principal():
    banco_raw = carregar_banco(ASSET)
    banco = [(n, caracteristicas(p)) for n, p in banco_raw]
    contagem_banco = Counter(n for n, _ in banco_raw)

    det = vision.HandLandmarker.create_from_options(vision.HandLandmarkerOptions(
        base_options=mp_tasks.BaseOptions(model_asset_path=MODELO),
        running_mode=vision.RunningMode.IMAGE, num_hands=1,
        min_hand_detection_confidence=0.5))

    cache = os.path.join(SAIDA, "deteccoes.pkl")
    if os.path.exists(cache):
        import pickle
        registros, sem_mao = pickle.load(open(cache, "rb"))
        LETRAS_ = []
    else:
        registros, sem_mao = [], Counter()
        LETRAS_ = LETRAS
    for letra in LETRAS_:
        pasta = os.path.join(BASE, letra)
        for arq in sorted(os.listdir(pasta)):
            if not arq.lower().endswith(".jpg"):
                continue
            img = mp.Image.create_from_file(os.path.join(pasta, arq))
            r = det.detect(img)
            if not r.hand_landmarks:
                sem_mao[letra] += 1
                registros.append({"letra": letra, "arquivo": arq, "detectada": False})
                continue
            p = np.array([(m.x, 1.0 - m.y, m.z) for m in r.hand_landmarks[0]], dtype=np.float64)
            registros.append({"letra": letra, "arquivo": arq, "detectada": True,
                              "pontos": p, "w": img.width, "h": img.height})

    if not os.path.exists(cache):
        import pickle
        os.makedirs(SAIDA, exist_ok=True)
        pickle.dump((registros, sem_mao), open(cache, "wb"))

    # Vazamento: alguma foto da base ja esta no banco (importador antigo)?
    vaz = 0
    for reg in registros:
        if reg["detectada"]:
            rel = reg["pontos"] - reg["pontos"][0]
            for _, bp in banco_raw:
                if np.abs(rel - bp).max() < 1e-4:
                    vaz += 1
                    break

    # Mao usada: compara o lado da mao no banco e na base (letras de palma de frente)
    frente = set("BLUV")
    lado_banco = Counter(mao_lado(p) for n, p in banco_raw if n in frente)
    lado_base = Counter(mao_lado(reg["pontos"] - reg["pontos"][0])
                        for reg in registros if reg["detectada"] and reg["letra"] in frente)

    resultados = {}
    for espelho in (False, True):
        linhas = []
        for reg in registros:
            if not reg["detectada"]:
                continue
            p = reg["pontos"].copy()
            # Foto quadrada -> convencao do banco (quadro 4:3): mesmo ajuste do celular
            fator = (reg["w"] / reg["h"]) / (4.0 / 3.0) if os.environ.get("SEM_AJUSTE") != "1" else 1.0
            p[:, 0] *= fator
            p[:, 2] *= fator
            if espelho:
                p[:, 0] = -p[:, 0]
            venc, dv, rival, aceita = classificar(caracteristicas(p), banco)
            linhas.append((reg["letra"], reg["arquivo"], venc, dv, rival, aceita))
        resultados["espelhada" if espelho else "original"] = linhas

    os.makedirs(SAIDA, exist_ok=True)
    resumo = {"banco_amostras_por_letra": dict(contagem_banco),
              "fotos_por_letra": {l: sum(1 for r in registros if r["letra"] == l) for l in LETRAS},
              "sem_mao_por_letra": dict(sem_mao),
              "fotos_ja_no_banco": vaz,
              "lado_banco": dict(lado_banco), "lado_base": dict(lado_base)}
    for modo, linhas in resultados.items():
        with open(os.path.join(SAIDA, f"resultado_{modo}.csv"), "w", newline="", encoding="utf-8") as f:
            w = csv.writer(f)
            w.writerow(["letra", "arquivo", "mais_parecida", "dist", "dist_rival", "aceita"])
            w.writerows(linhas)
        por = defaultdict(Counter)
        conf = defaultdict(Counter)
        for letra, _, venc, _, _, aceita in linhas:
            c = por[letra]
            c["n"] += 1
            c["top1"] += venc == letra
            c["aceita_certa"] += aceita and venc == letra
            c["aceita_errada"] += aceita and venc != letra
            c["recusada"] += not aceita
            conf[letra][venc] += 1
        tot = Counter()
        for c in por.values():
            tot.update(c)
        resumo[modo] = {"por_letra": {l: dict(por[l]) for l in LETRAS}, "total": dict(tot),
                        "confusao": {l: dict(conf[l].most_common(4)) for l in LETRAS}}
    with open(os.path.join(SAIDA, "resumo.json"), "w", encoding="utf-8") as f:
        json.dump(resumo, f, ensure_ascii=False, indent=1)
    print(json.dumps({k: resumo[k] for k in ("fotos_ja_no_banco", "lado_banco", "lado_base",
                                             "sem_mao_por_letra")}, ensure_ascii=False))
    for modo in ("original", "espelhada"):
        print(modo, resumo[modo]["total"])


if __name__ == "__main__":
    principal()
