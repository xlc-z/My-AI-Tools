"""酷狗客户端密钥库 KGMusicV3.db 读取（魔改 SQLCipher，逐页 AES-128-CBC）。

酷狗 Windows 客户端把 KGG(v5) 每首歌的 ekey 存在 ``%APPDATA%\\KuGou8\\KGMusicV3.db``。
它不是标准 SQLite：每页 1024 字节，用固定主密钥按页号派生出的 AES-128-CBC 密钥/IV
逐页加密（魔改 SQLCipher）。解密后就是普通 SQLite 数据库，``ShareFileItems`` 表里的
``EncryptionKeyId``（即 KGG 头部的 audio_hash）→ ``EncryptionKey``（QMC EKey 字符串）。
"""
from __future__ import annotations

import hashlib
import os
import sqlite3
import struct
import tempfile
from functools import lru_cache
from pathlib import Path

from Crypto.Cipher import AES

PAGE_SIZE = 0x400
SQLITE_HEADER = b"SQLite format 3\x00"

# 16 字节主密钥 + 页号(le uint32) + 固定尾 "sAlT" → MD5 得到该页的 AES-128 密钥
_MASTER_KEY = bytes(
    [0x1D, 0x61, 0x31, 0x45, 0xB2, 0x47, 0xBF, 0x7F, 0x3D, 0x18, 0x96, 0x72, 0x14, 0x4F, 0xE4, 0xBF]
)
_MASTER_TAIL = b"sAlT"


def default_kgg_db_path() -> Path | None:
    """酷狗客户端密钥库的默认位置（存在才返回，否则 None）。"""
    appdata = os.environ.get("APPDATA")
    if not appdata:
        return None
    base = Path(appdata)
    for name in ("KuGou8", "Kugou8"):
        candidate = base / name / "KGMusicV3.db"
        if candidate.is_file():
            return candidate
    return None


def _iv_seed(seed: int) -> int:
    """uint32 语义：seed * 0x9EF4 - (seed / 0xCE26) * 0x7FFFFF07，带符号修正。"""
    left = (seed * 0x9EF4) & 0xFFFFFFFF
    right = (seed // 0xCE26) * 0x7FFFFF07 & 0xFFFFFFFF
    value = (left - right) & 0xFFFFFFFF
    if value & 0x80000000:
        value = (value + 0x7FFFFF07) & 0xFFFFFFFF
    return value


def _page_iv(page: int) -> bytes:
    state = (page + 1) & 0xFFFFFFFF
    raw = bytearray()
    for _ in range(4):
        state = _iv_seed(state)
        raw += struct.pack("<I", state)
    return hashlib.md5(bytes(raw)).digest()


def _page_key(page: int) -> bytes:
    return hashlib.md5(_MASTER_KEY + struct.pack("<I", page) + _MASTER_TAIL).digest()


def _aes_page_decrypt(data: bytes, page: int) -> bytes:
    return AES.new(_page_key(page), AES.MODE_CBC, _page_iv(page)).decrypt(data)


def decrypt_db(raw: bytes) -> bytes:
    """把魔改 SQLCipher 的 KGMusicV3.db 解密为普通 SQLite 字节串。"""
    if raw[:16] == SQLITE_HEADER:
        return raw
    if not raw or len(raw) % PAGE_SIZE:
        raise ValueError(f"KGMusicV3.db 大小非法（{len(raw)} 不是 {PAGE_SIZE} 的整数倍）")
    if len(raw) < PAGE_SIZE:
        raise ValueError("KGMusicV3.db 过短")

    buf = bytearray(raw)
    o10, o14 = struct.unpack_from("<II", buf, 0x10)
    v6 = ((o10 & 0xFF) << 8) | ((o10 & 0xFF00) << 16)
    if o14 != 0x20204000 or ((v6 - 0x200) & 0xFFFFFFFF) > 0xFE00 or ((v6 - 1) & v6) != 0:
        raise ValueError("不是酷狗 KGMusicV3.db（首页头部校验失败）")

    # 第 1 页：0x10..0x18 先用 0x08..0x10 替换后再解密，解密结果应还原为原 0x10..0x18
    expected = bytes(buf[0x10:0x18])
    buf[0x10:0x18] = buf[0x08:0x10]
    buf[0x10:PAGE_SIZE] = _aes_page_decrypt(bytes(buf[0x10:PAGE_SIZE]), 1)
    if bytes(buf[0x10:0x18]) != expected:
        raise ValueError("KGMusicV3.db 首页解密校验失败")
    buf[:0x10] = SQLITE_HEADER

    pages = len(buf) // PAGE_SIZE
    for page in range(2, pages + 1):
        start = (page - 1) * PAGE_SIZE
        buf[start : start + PAGE_SIZE] = _aes_page_decrypt(bytes(buf[start : start + PAGE_SIZE]), page)
    return bytes(buf)


def _open_sqlite(sqlite_bytes: bytes) -> tuple[sqlite3.Connection, Path | None]:
    """优先用 Connection.deserialize（Py3.11+），否则落临时文件（Py3.10 兜底）。"""
    conn = sqlite3.connect(":memory:")
    deserialize = getattr(conn, "deserialize", None)
    if deserialize is not None:
        try:
            deserialize(sqlite_bytes)
            return conn, None
        except sqlite3.Error:
            conn.close()
    fd, name = tempfile.mkstemp(suffix=".sqlite")
    with os.fdopen(fd, "wb") as fp:
        fp.write(sqlite_bytes)
    path = Path(name)
    return sqlite3.connect(f"file:{path}?mode=ro", uri=True), path


def extract_keys(sqlite_bytes: bytes) -> dict[str, str]:
    """从已解密的 SQLite 字节里读出 audio_hash -> ekey 映射。

    首选 ``ShareFileItems``（EncryptionKeyId -> EncryptionKey）；有些 KGG 的密钥不在该表
    （例如只被酷狗当作下载歌曲记录过），这时用 ``DownloadItem`` 的 EnHash -> EnKey 兜底。
    """
    conn, tmp_path = _open_sqlite(sqlite_bytes)
    try:
        rows = conn.execute(
            "SELECT EncryptionKeyId, EncryptionKey FROM ShareFileItems "
            "WHERE EncryptionKey IS NOT NULL AND EncryptionKey != ''"
        ).fetchall()
        keys = {str(k): str(v) for k, v in rows if k}
        try:
            dl_rows = conn.execute(
                "SELECT EnHash, EnKey FROM DownloadItem "
                "WHERE EnHash IS NOT NULL AND EnHash != '' AND EnKey IS NOT NULL AND EnKey != ''"
            ).fetchall()
        except sqlite3.Error:
            dl_rows = []
        for k, v in dl_rows:
            keys.setdefault(str(k), str(v))
    finally:
        conn.close()
        if tmp_path is not None:
            tmp_path.unlink(missing_ok=True)
    return keys


@lru_cache(maxsize=4)
def _load_keys_cached(db_path: str, mtime_ns: int, size: int) -> dict[str, str]:
    raw = Path(db_path).read_bytes()
    return extract_keys(decrypt_db(raw))


def load_key_map(db_path: Path) -> dict[str, str]:
    """读取 KGMusicV3.db 的 audio_hash -> ekey 映射（按路径/修改时间/大小缓存）。"""
    path = Path(db_path)
    stat = path.stat()
    return _load_keys_cached(str(path.resolve()), stat.st_mtime_ns, stat.st_size)
