import json
import os
from pathlib import Path
import shutil
import sys
import tempfile

from mutagen.aac import AAC
from mutagen.flac import FLAC
from mutagen.id3 import ID3, ID3NoHeaderError, TPE1, TIT2, TALB
from mutagen.mp3 import MP3
from mutagen.mp4 import MP4
from mutagen.wave import WAVE
from mutagen._riff import RiffFile

fields = ('artist', 'title', 'album')
frames = (TPE1, TIT2, TALB)
info_keys = ('IART', 'INAM', 'IPRD')
types = {'.wav': WAVE, '.mp3': MP3, '.flac': FLAC, '.m4a': MP4, '.aac': AAC}


def wave_info(path, changes=None):
    result = {}
    with open(path, 'r+b' if changes else 'rb') as stream:
        root = RiffFile(stream).root
        lists = [c for c in root.subchunks() if c.id == 'LIST' and c.name == 'INFO']
        if changes and not lists:
            lists.append(root.insert_chunk('LIST', b'INFO'))
        for group in lists:
            for key, code in zip(fields, info_keys):
                if changes and key in changes:
                    while code in group:
                        del group[code]
                    if changes[key]:
                        group.insert_chunk(code, changes[key].encode() + b'\0')
                if code in group:
                    raw = group[code].read().rstrip(b'\0')
                    try:
                        result[key] = raw.decode()
                    except UnicodeDecodeError:
                        result[key] = raw.decode('cp932', 'replace')
    return result


def process(path, changes=None):
    ext = path.suffix.lower()
    audio = types[ext](path)
    if ext == '.aac':
        try:
            tags = ID3(path)
        except ID3NoHeaderError:
            tags = ID3()
    else:
        if audio.tags is None:
            audio.add_tags()
        tags = audio.tags
    if ext == '.m4a':
        keys = ('©ART', '©nam', '©alb')
    elif ext == '.flac':
        keys = fields
    else:
        keys = tuple(frame.__name__ for frame in frames)
    values = wave_info(path) if ext == '.wav' else {}
    for name, key, frame in zip(fields, keys, frames):
        if key in tags:
            values[name] = str(tags[key]) if isinstance(tags, ID3) else '; '.join(tags[key])
        if changes and name in changes:
            if key in tags:
                del tags[key]
            if changes[name]:
                tags[key] = frame(encoding=1, text=[changes[name]]) if isinstance(tags, ID3) else [changes[name]]
    if changes:
        if ext == '.aac':
            tags.save(path)
        else:
            audio.save()
        if ext == '.wav':
            wave_info(path, changes)
    return dict(values, rate=audio.info.sample_rate, bits=getattr(audio.info, 'bits_per_sample', 0))


def update(path, changes):
    # Verify a sibling copy before replacing the original.
    if path.is_symlink():
        raise ValueError('リンク先のファイルを直接開いてください。')
    before = path.stat()
    fd, name = tempfile.mkstemp(dir=path.parent, suffix=path.suffix)
    os.close(fd)
    temp = Path(name)
    try:
        shutil.copyfile(path, temp)
        process(temp, changes)
        saved = process(temp)
        if any(saved.get(k, '') != v for k, v in changes.items()):
            raise ValueError('タグの保存結果を確認できません。')
        after = path.stat()
        if (before.st_ino, before.st_mtime_ns, before.st_size) != (after.st_ino, after.st_mtime_ns, after.st_size):
            raise ValueError('処理中にファイルが変更されました。')
        os.replace(temp, path)
        return saved
    finally:
        temp.unlink(missing_ok=True)


for line in sys.stdin.buffer:
    try:
        request = json.loads(line)
        path = Path(request['path'])
        changes = request.get('changes')
        result = update(path, changes) if changes else process(path)
    except Exception as exc:
        result = {'error': str(exc) or type(exc).__name__}
    print(json.dumps(result), flush=True)
