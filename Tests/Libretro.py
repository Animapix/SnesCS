"""Contrôle facultatif avec Python 64 bits et un cœur Snes9x libretro fourni séparément."""
import ctypes as c
import os
from pathlib import Path
import sys

core = c.CDLL(str(Path(sys.argv[1]).resolve()))
rom = Path(sys.argv[2]).resolve()
buffers = []
directories = os.fsencode(Path(sys.argv[1]).resolve().parent)
frame = 0
peak = 0
def callback(name, result, arguments, function):
    prototype = c.CFUNCTYPE(result, *arguments)
    wrapped = prototype(function)
    buffers.append(wrapped)
    getattr(core, "retro_set_" + name)(wrapped)

def environment(command, data):
    if command in (9, 31): # répertoires système / sauvegarde
        c.cast(data, c.POINTER(c.c_char_p))[0] = directories
        return True
    if command in (10, 11, 16, 18): # format vidéo, entrées et options
        return True
    if command == 3:
        c.cast(data,c.POINTER(c.c_bool))[0] = True
        return True
    return False

def batch(samples, count):
    global peak
    if frame > 80:
        peak = max(peak, max((abs(x) for x in samples[:2*count]),default=0))
    return count

def pad(port, device, index, button):
    return int(port==0 and ((button==3 and 65<=frame<=68) or (button==7 and 80<=frame<=140)))

callback("environment",c.c_bool,[c.c_uint,c.c_void_p],environment)
callback("video_refresh",None,[c.c_void_p,c.c_uint,c.c_uint,c.c_size_t],lambda *args:None)
callback("audio_sample",None,[c.c_int16,c.c_int16],lambda *args:None)
callback("audio_sample_batch",c.c_size_t,[c.POINTER(c.c_int16),c.c_size_t],batch)
callback("input_poll",None,[],lambda:None)
callback("input_state",c.c_int16,[c.c_uint]*4,pad)
class Game(c.Structure):
    _fields_=[("path",c.c_char_p),("data",c.c_void_p),("size",c.c_size_t),("meta",c.c_char_p)]
class Info(c.Structure):
    _fields_=[("name",c.c_char_p),("version",c.c_char_p),("extensions",c.c_char_p),("fullpath",c.c_bool),("extract",c.c_bool)]

info=Info()
core.retro_get_system_info(c.byref(info))
core.retro_init()
raw=c.create_string_buffer(rom.read_bytes())
game=Game(os.fsencode(rom),c.cast(raw,c.c_void_p),rom.stat().st_size,None)
core.retro_load_game.restype=c.c_bool
if not core.retro_load_game(c.byref(game)):
    raise RuntimeError(f"Chargement impossible : {rom}")
try:
    for frame in range(180):
        core.retro_run()
    core.retro_get_memory_data.restype=c.c_void_p
    core.retro_get_memory_size.restype=c.c_size_t
    size=core.retro_get_memory_size(2)
    if size<0x12008:
        raise RuntimeError("WRAM indisponible")
    wram=(c.c_ubyte*size).from_address(core.retro_get_memory_data(2))
    print(info.name.decode(),info.version.decode(),rom.stem,"résultat",wram[0x12004],"signature",wram[0x12005],"pic PCM",peak)
    if rom.stem=="LaTraversee":
        if peak<100: raise RuntimeError("Sortie PCM silencieuse")
    elif tuple(wram[0x12004:0x12006])!=(42,0xa7):
        raise RuntimeError("Résultat de cartouche incorrect")
finally:
    core.retro_unload_game()
    core.retro_deinit()
