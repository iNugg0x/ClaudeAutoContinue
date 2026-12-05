#!/usr/bin/env python3
"""Converte Lang/src/<xx>.pos (um texto por linha, pela ordem de en.txt) em Lang/<xx>.txt (chave=texto) e valida."""
import re, sys, glob, os
here = os.path.dirname(os.path.abspath(__file__))
lang_dir = os.path.dirname(here)
en_lines = [l.rstrip('\n') for l in open(os.path.join(lang_dir, 'en.txt'), encoding='utf-8') if l.strip() and not l.startswith('#')]
keys = [l.split('=', 1)[0] for l in en_lines]
en = [l.split('=', 1)[1] for l in en_lines]
ph = lambda t: sorted(re.findall(r'\{\d\}', t))
ok = True
for pos in sorted(glob.glob(os.path.join(here, '*.pos'))):
    code = os.path.basename(pos)[:-4]
    lines = [l.rstrip('\n') for l in open(pos, encoding='utf-8')]
    if len(lines) != len(keys):
        print(f'[{code}] ERRO: {len(lines)} linhas, esperadas {len(keys)}'); ok = False; continue
    bad = [(i + 1, keys[i]) for i in range(len(keys)) if ph(lines[i]) != ph(en[i]) or lines[i].strip() == '' or ('\\n' in en[i]) != ('\\n' in lines[i])]
    if bad:
        print(f'[{code}] ERRO nos marcadores/linhas vazias: {bad[:8]}'); ok = False; continue
    with open(os.path.join(lang_dir, code + '.txt'), 'w', encoding='utf-8') as f:
        f.write(f'# Translations — {code}. Formato: chave=texto. \\n = nova linha.\n')
        for k, v in zip(keys, lines): f.write(f'{k}={v}\n')
    print(f'[{code}] OK ({len(lines)} textos)')
sys.exit(0 if ok else 1)
