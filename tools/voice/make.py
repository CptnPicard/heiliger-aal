"""Makes the game's spoken lines with Piper (local text to speech).

    tools/voice/.venv/bin/python tools/voice/make.py          # only lines without a file yet
    tools/voice/.venv/bin/python tools/voice/make.py --all    # all of them again, but not those with "keep": true
    tools/voice/.venv/bin/python tools/voice/make.py knight_kratzer   # just these

Reads lines.json, writes web/assets/voice/<file>.m4a (AAC, via macOS afconvert),
web/assets/voice/index.json ({ shown text: file }) for the game and
web/assets/voice/lines.json for the listening page (web/test/voices.html).

A line is said by one voice (voice, speaker, length, pitch, say) or made of
`parts`, each with its own voice and words, `gap` seconds apart (default 0.5;
a part's own `gap` is the pause before it): so one can mutter the first half
and shout the second, or stretch one word (a part of its own, slow `length`).
A part's `gain` makes it louder (emphasis). A part with `at` starts that many seconds into the line instead.

Setup (once): python3 -m venv .venv && .venv/bin/pip install piper-tts, then
.venv/bin/python -m piper.download_voices --download-dir models <voice>.
"""
import json, os, subprocess, sys, tempfile, wave

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, '..', '..', 'web', 'assets', 'voice')
PIPER = os.path.join(HERE, '.venv', 'bin', 'piper')
RATE = 22050   # parts are brought to one rate before they are joined


# deeper (< 1) or higher (> 1): played back at another rate, like a tape; slower
# too, so give such a line a `length` < 1 to keep its pace
def retune(wav, pitch):
    with wave.open(wav, 'rb') as r:
        params, frames = r.getparams(), r.readframes(r.getnframes())
    with wave.open(wav, 'wb') as w:
        w.setparams(params._replace(framerate=int(round(params.framerate * pitch))))
        w.writeframes(frames)


# one voice saying one thing → 16 bit mono frames at RATE
def speak(part, tmp, n):
    raw, wav = os.path.join(tmp, 'raw%d.wav' % n), os.path.join(tmp, 'part%d.wav' % n)
    model = os.path.join(HERE, 'models', part['voice'] + '.onnx')
    subprocess.run([PIPER, '-m', model, '-s', str(part.get('speaker', 0)), '--length-scale', str(part.get('length', 1.0)),
                    '--sentence-silence', str(part.get('pause', 0.2)), '-f', raw],
                   input=part['say'].encode('utf-8'), check=True, stderr=subprocess.DEVNULL)
    if part.get('pitch', 1) != 1: retune(raw, part['pitch'])
    subprocess.run(['afconvert', '-f', 'WAVE', '-d', 'LEI16@%d' % RATE, '-c', '1', raw, wav], check=True)
    with wave.open(wav, 'rb') as r:
        frames = r.readframes(r.getnframes())
    if part.get('gain', 1) != 1:   # louder (> 1) or softer, for an emphasised word
        import array
        a = array.array('h', frames)
        a = array.array('h', (max(-32767, min(32767, int(x * part['gain']))) for x in a))
        frames = a.tobytes()
    return frames


def make(line, target):
    parts = line.get('parts') or [line]
    silence = lambda sec: b'\0\0' * int(RATE * sec)
    with tempfile.TemporaryDirectory() as tmp:
        # each part after the first waits its own `gap` (else the line's)
        # or starts at `at` seconds into the line (to match the game's timing)
        frames = b''
        for i, p in enumerate(parts):
            if 'at' in p:
                pad = int(RATE * p['at']) * 2 - len(frames)
                if pad < 0: print('  ! %s: part %d starts %.2f s late' % (line['file'], i, -pad / 2 / RATE))
                frames += b'\0' * max(0, pad)
            elif i:
                frames += silence(p.get('gap', line.get('gap', 0.5)))
            frames += speak(p, tmp, i)
        wav = os.path.join(tmp, 'line.wav')
        with wave.open(wav, 'wb') as w:
            w.setnchannels(1); w.setsampwidth(2); w.setframerate(RATE)
            w.writeframes(frames)
        subprocess.run(['afconvert', '-f', 'm4af', '-d', 'aac', '-b', '40000', wav, target], check=True)


def words(l):
    return ' … '.join(p['say'] for p in l['parts']) if l.get('parts') else l['say']


def main(args):
    lines = json.load(open(os.path.join(HERE, 'lines.json'), encoding='utf-8'))['lines']
    os.makedirs(OUT, exist_ok=True)
    every = '--all' in args
    only = [a for a in args if not a.startswith('--')]
    for l in lines:
        target = os.path.join(OUT, l['file'] + '.m4a')
        if only and l['file'] not in only: continue
        if not only and not every and os.path.exists(target): continue
        # Piper never says a line the same way twice: a chosen take is only made again when named
        if not only and l.get('keep') and os.path.exists(target): continue
        make(l, target)
        print('made', l['file'], '-', words(l))
    # for the listening page: every line with its voices
    page = [{'file': l['file'], 'say': words(l), 'note': l.get('note'),
             'voice': ' + '.join(p['voice'] for p in (l.get('parts') or [l]))} for l in lines]
    json.dump(page, open(os.path.join(OUT, 'lines.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    index = {l['text']: l['file'] for l in lines if l.get('text')}
    json.dump(index, open(os.path.join(OUT, 'index.json'), 'w', encoding='utf-8'), ensure_ascii=False, indent=1)
    print('index:', len(index), 'lines')


if __name__ == '__main__':
    main(sys.argv[1:])
