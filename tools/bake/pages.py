"""Страница мира в ASTC: A — готовый свет (sRGB, 6×6), B — рельеф, вода и солнце (6×6, вдвое мельче). Уменьшенные уровни считаются в линейном пространстве.
Ближний файл — все уровни; дальний массив — уровни от 256 точек, он всегда в памяти, поэтому подгрузка страницы не видна."""
import numpy as np
import cv2
import astc_encoder as ae
from scans import srgb

NEAR_A, NEAR_B, FAR_A, FAR_B = 1024, 512, 256, 128
LOW = 8                              # самый мелкий уровень
_ctx = {}


def astc(im, block=6, srgb_=False, q=None):
    h, w = im.shape[:2]
    if im.ndim == 3 and im.shape[2] == 3:
        im = np.dstack([im, np.full((h, w), 255, np.uint8)])
    k = (block, srgb_, q)
    if k not in _ctx:
        c = ae.ASTCConfig(ae.ASTCProfile.LDR_SRGB if srgb_ else ae.ASTCProfile.LDR, block, block, 1, q or 60)
        _ctx[k] = ae.ASTCContext(c, 1)
    return _ctx[k].compress(ae.ASTCImage(ae.ASTCType.U8, w, h, 1, np.ascontiguousarray(im).tobytes()), ae.ASTCSwizzle.from_str('RGBA'))


def half(a):
    h, w = a.shape[:2]
    return a.reshape(h // 2, 2, w // 2, 2, -1).mean((1, 3))


def levels(a, low):
    out = [a]
    while out[-1].shape[0] > low:
        out.append(half(out[-1]).astype(np.float32))
    return out


def codeA(a, scale):
    return (np.clip(srgb(np.clip(a / scale, 0, 1)), 0, 1) * 255 + .5).astype(np.uint8)


def codeB(b):
    """Наклон хранится с запасом ±0,5; плёнка и солнце — как есть."""
    o = np.empty_like(b); o[..., 0] = b[..., 0] + .5; o[..., 1] = b[..., 1] + .5; o[..., 2:] = b[..., 2:]
    return (np.clip(o, 0, 1) * 255 + .5).astype(np.uint8)


def page(A, B, scale):
    """Возвращает (байты ближней страницы, байты дальнего A, байты дальнего B)."""
    a = [astc(codeA(l, scale), 6, True) for l in levels(A.astype(np.float32), LOW)]
    fa = b''.join(a[2:])
    if B is None:
        return b''.join(a), fa, b''
    b = [astc(codeB(l), 6) for l in levels(half(B).astype(np.float32), LOW)]
    return b''.join(a) + b''.join(b), fa, b''.join(b[2:])


def size(n, low=LOW):
    s = 0
    while n >= low:
        s += ((n + 5) // 6) ** 2 * 16; n //= 2
    return s
