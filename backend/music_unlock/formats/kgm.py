"""酷狗音乐 KGM / KGMA / VPR / KGG 解密器。

- v3/v4（.kgm/.kgma/.vpr）：文件级离线解密，内置公开公钥即可。
- v5（.kgg）：头部 ``audio_hash`` → 查本机酷狗客户端密钥库 KGMusicV3.db 得到 ekey，
  再走 QMC 流密码（与 QQ 音乐 v2 相同的 Map/RC4 实现）还原音频流。
"""
from __future__ import annotations

import hashlib
import lzma
import os
from pathlib import Path

from ..ciphers import derive_master_key, make_qmc2_stream
from ..errors import FormatError, KeyError_
from ..kugou_db import default_kgg_db_path, load_key_map
from ..model import DecodeResult, sniff_container
from .base import DecodeOptions, Decoder

KGM_MAGIC = bytes(
    [0x7C, 0xD5, 0x32, 0xEB, 0x86, 0x02, 0x7F, 0x4B, 0xA8, 0xAF, 0xA6, 0x8E, 0x0F, 0xFF, 0x99, 0x14]
)
VPR_MAGIC = bytes(
    [0x05, 0x28, 0xBC, 0x96, 0xE9, 0xE4, 0x5A, 0x43, 0x91, 0xAA, 0xBD, 0xD0, 0x7A, 0xF5, 0x36, 0x31]
)
HEADER_LEN = 1024
OWN_KEY_LEN = 17
BLOCK = 16

# 公开的 MEND 表（272 字节，数据常量）
MEND_TABLE = bytes(
    [
        0xB8, 0xD5, 0x3D, 0xB2, 0xE9, 0xAF, 0x78, 0x8C, 0x83, 0x33, 0x71, 0x51, 0x76, 0xA0, 0xCD, 0x37,
        0x2F, 0x3E, 0x35, 0x8D, 0xA9, 0xBE, 0x98, 0xB7, 0xE7, 0x8C, 0x22, 0xCE, 0x5A, 0x61, 0xDF, 0x68,
        0x69, 0x89, 0xFE, 0xA5, 0xB6, 0xDE, 0xA9, 0x77, 0xFC, 0xC8, 0xBD, 0xBD, 0xE5, 0x6D, 0x3E, 0x5A,
        0x36, 0xEF, 0x69, 0x4E, 0xBE, 0xE1, 0xE9, 0x66, 0x1C, 0xF3, 0xD9, 0x02, 0xB6, 0xF2, 0x12, 0x9B,
        0x44, 0xD0, 0x6F, 0xB9, 0x35, 0x89, 0xB6, 0x46, 0x6D, 0x73, 0x82, 0x06, 0x69, 0xC1, 0xED, 0xD7,
        0x85, 0xC2, 0x30, 0xDF, 0xA2, 0x62, 0xBE, 0x79, 0x2D, 0x62, 0x62, 0x3D, 0x0D, 0x7E, 0xBE, 0x48,
        0x89, 0x23, 0x02, 0xA0, 0xE4, 0xD5, 0x75, 0x51, 0x32, 0x02, 0x53, 0xFD, 0x16, 0x3A, 0x21, 0x3B,
        0x16, 0x0F, 0xC3, 0xB2, 0xBB, 0xB3, 0xE2, 0xBA, 0x3A, 0x3D, 0x13, 0xEC, 0xF6, 0x01, 0x45, 0x84,
        0xA5, 0x70, 0x0F, 0x93, 0x49, 0x0C, 0x64, 0xCD, 0x31, 0xD5, 0xCC, 0x4C, 0x07, 0x01, 0x9E, 0x00,
        0x1A, 0x23, 0x90, 0xBF, 0x88, 0x1E, 0x3B, 0xAB, 0xA6, 0x3E, 0xC4, 0x73, 0x47, 0x10, 0x7E, 0x3B,
        0x5E, 0xBC, 0xE3, 0x00, 0x84, 0xFF, 0x09, 0xD4, 0xE0, 0x89, 0x0F, 0x5B, 0x58, 0x70, 0x4F, 0xFB,
        0x65, 0xD8, 0x5C, 0x53, 0x1B, 0xD3, 0xC8, 0xC6, 0xBF, 0xEF, 0x98, 0xB0, 0x50, 0x4F, 0x0F, 0xEA,
        0xE5, 0x83, 0x58, 0x8C, 0x28, 0x2C, 0x84, 0x67, 0xCD, 0xD0, 0x9E, 0x47, 0xDB, 0x27, 0x50, 0xCA,
        0xF4, 0x63, 0x63, 0xE8, 0x97, 0x7F, 0x1B, 0x4B, 0x0C, 0xC2, 0xC1, 0x21, 0x4C, 0xCC, 0x58, 0xF5,
        0x94, 0x52, 0xA3, 0xF3, 0xD3, 0xE0, 0x68, 0xF4, 0x00, 0x23, 0xF3, 0x5E, 0x0A, 0x7B, 0x93, 0xDD,
        0xAB, 0x12, 0xB2, 0x13, 0xE8, 0x84, 0xD7, 0xA7, 0x9F, 0x0F, 0x32, 0x4C, 0x55, 0x1D, 0x04, 0x36,
        0x52, 0xDC, 0x03, 0xF3, 0xF9, 0x4E, 0x42, 0xE9, 0x3D, 0x61, 0xEF, 0x7C, 0xB6, 0xB3, 0x93, 0x50,
    ]
)

DEFAULT_KEY_PATH = Path(__file__).resolve().parents[2] / "assets" / "kugou_key.xz"
_KEY_RAW_SIZE = 73_155_904
_KEY_RAW_SHA256 = "e33b0c963bfbe0a9b9ce9bd38ef758d7d3a20d6fad6b5050702668602bf14211"


def _load_pub_key(key_path: Path, want_len: int) -> bytes:
    """按需加载酷狗公钥（前 want_len 字节）。

    优先用本机已解压缓存（%LOCALAPPDATA%\\MusicUnlock\\cache\\kugou_key.bin），只读取当前
    文件实际会用到的前缀（如 164MB KGMA 只需约 10.8MB，而不是整份 73MB 公钥），
    大幅降低内存峰值；缓存不存在/校验不过时再解压 kugou_key.xz 并写回缓存。
    """
    explicit = Path(key_path)
    is_default = False
    try:
        is_default = explicit.resolve() == DEFAULT_KEY_PATH.resolve()
    except OSError:
        is_default = False

    if not is_default:
        if not explicit.is_file():
            raise FormatError(f"缺少酷狗公钥文件: {explicit}（可用 --kgm-key 指定）")
        raw = lzma.decompress(explicit.read_bytes())
        return raw[:want_len] if 0 <= want_len < len(raw) else raw

    cache = Path(os.environ.get("LOCALAPPDATA", "")) / "MusicUnlock" / "cache" / "kugou_key.bin"
    if cache.is_file():
        try:
            if cache.stat().st_size == _KEY_RAW_SIZE:
                h = hashlib.sha256()
                with cache.open("rb") as fp:
                    for chunk in iter(lambda: fp.read(1 << 20), b""):
                        h.update(chunk)
                if h.hexdigest() == _KEY_RAW_SHA256:
                    with cache.open("rb") as fp:
                        prefix = fp.read(max(0, want_len))
                    if len(prefix) >= min(max(0, want_len), _KEY_RAW_SIZE):
                        return prefix
        except OSError:
            pass

    if not explicit.is_file():
        raise FormatError(f"缺少酷狗公钥文件: {explicit}（可用 --kgm-key 指定）") from None
    raw = lzma.decompress(explicit.read_bytes())
    try:
        cache.parent.mkdir(parents=True, exist_ok=True)
        tmp = cache.with_name(f".kugou_key.{os.getpid()}.tmp")
        tmp.write_bytes(raw)
        os.replace(tmp, cache)
    except OSError:
        pass
    return raw[:want_len] if 0 <= want_len < len(raw) else raw


def _scramble(value: int) -> int:
    """公开的字节变换：value ^ ((value & 0x0F) << 4)。"""
    return value ^ ((value & 0x0F) << 4)


def _inverse_scramble(value: int, xor: int) -> int:
    """_scramble(x ^ xor) == value 时的 x。"""
    low = value & 0x0F
    high = (value >> 4) & 0x0F
    return (((high ^ low) << 4) | low) ^ xor


class KgmDecoder(Decoder):
    name = "酷狗音乐 KGM"
    extensions = frozenset({".kgm", ".kgma", ".vpr", ".kgg", ".kgm.flac", ".vpr.flac"})

    def __init__(self):
        self._phase_cache: dict[tuple, tuple] = {}

    # -- 组合查找表：给定相位与列，输出 [pub_value][cipher_byte] -> plain --
    def _phase_tables(self, phase: int, own_key: bytes, pub_key: bytes) -> tuple:
        cache_key = (phase, own_key, pub_key)
        cached = self._phase_cache.get(cache_key)
        if cached is not None:
            return cached
        mend = len(MEND_TABLE)
        columns = []
        for col in range(BLOCK):
            own_idx = (phase * BLOCK + col) % OWN_KEY_LEN
            pub_idx = (phase * BLOCK + col) % mend
            table = []
            for pub_value in range(256):  # pub_value 是单字节，只有 256 种取值
                xormask = _scramble(pub_value ^ MEND_TABLE[pub_idx])
                # 解密：plain = forward_own_table(cipher) ^ pub掩码
                table.append(bytes(_scramble(v ^ own_key[own_idx]) ^ xormask for v in range(256)))
            columns.append(table)
        tables = tuple(columns)
        self._phase_cache[cache_key] = tables
        return tables

    @staticmethod
    def _read_file_into_bytearray(path: Path) -> bytearray:
        """整文件读入单个 bytearray，避免 bytes + bytearray 两份大缓冲同时存在。"""
        size = path.stat().st_size
        buf = bytearray(size)
        view = memoryview(buf)
        pos = 0
        with path.open("rb") as fp:
            while pos < size:
                got = fp.readinto(view[pos:])
                if not got:
                    break
                pos += got
        if pos != size:
            del buf[pos:]
        return buf

    def decode(self, path: Path, opts: DecodeOptions) -> DecodeResult:
        data = self._read_file_into_bytearray(path)
        if len(data) < HEADER_LEN + 16:
            raise FormatError(f"{path.name}: 文件过短")
        header = bytes(data[:HEADER_LEN])
        magic = header[:16]
        if magic != KGM_MAGIC and magic != VPR_MAGIC:
            raise FormatError(f"{path.name}: 不是 KGM/VPR 文件")

        audio_offset = int.from_bytes(header[0x10:0x14], "little")
        crypto_version = int.from_bytes(header[0x14:0x18], "little")
        crypto_test = header[0x1C:0x2C]  # 16 字节自检密钥材料

        if crypto_version == 5:
            return self._decode_v5(path, data, header, audio_offset, opts)

        key_path = opts.kgm_key or DEFAULT_KEY_PATH
        if audio_offset < 0 or audio_offset > len(data):
            raise FormatError(f"{path.name}: 音频偏移非法（{audio_offset}）")
        block_count = (len(data) - audio_offset + BLOCK - 1) // BLOCK
        pub_key = _load_pub_key(Path(key_path), block_count)

        own_key = crypto_test + b"\x00"  # 17 字节
        # 原地去掉文件头，音频数据只保留一份 bytearray；下面按模 272 的等价位置类原地解密。
        del data[:audio_offset]
        buf = data
        total = len(buf)
        pub_len = len(pub_key)
        if block_count > pub_len:
            raise FormatError(f"{path.name}: 公钥耗尽（文件过大或损坏）")

        # 与逐块实现完全等价：对块号 b = 17k + p、块内列 c，音频位置 = 272k + 16p + c。
        # 同一 (p,c) 位置上，own_key 变换表与 MEND 掩码表固定；用 bytes.translate（C 实现）
        # 做字节替换，再用大整数按位异或完成整段掩码异或，最后按步长写回原缓冲区。
        own_tables = [
            bytes(_scramble(v ^ own_key[idx]) for v in range(256))
            for idx in range(OWN_KEY_LEN)
        ]
        group_stride = BLOCK * OWN_KEY_LEN  # 272
        for rel in range(min(group_stride, total)):
            p, _col = divmod(rel, BLOCK)
            n = (total - 1 - rel) // group_stride + 1
            cipher = bytes(buf[rel::group_stride])
            transformed = cipher.translate(own_tables[rel % OWN_KEY_LEN])
            mask_table = bytes(_scramble(v ^ MEND_TABLE[rel]) for v in range(256))
            masked = pub_key[p::OWN_KEY_LEN][:n].translate(mask_table)
            plain = int.from_bytes(transformed, "little") ^ int.from_bytes(masked, "little")
            buf[rel::group_stride] = plain.to_bytes(n, "little")

        return DecodeResult(
            payload=buf,
            container=sniff_container(bytes(buf[:64])),
            source=f"kgm-v{crypto_version}",
        )

    def decode_to_file(self, path: Path, opts: DecodeOptions, out_path: Path) -> DecodeResult:
        """流式解密 KGM/KGMA v1~v4 到磁盘，避免把整首大音频读进内存。

        与 decode() 逐字节等价：按 272 字节（17 块 × 16 列）为一组，每次只读约 4 MB
        （整数个组）原地解密后立即写出；内存只保留当前分块 + 按需加载的公钥前缀。
        v5（KGG）走原路径（通常文件较小）。
        """
        file_size = path.stat().st_size
        with path.open("rb") as src:
            header = src.read(HEADER_LEN)
            if len(header) < HEADER_LEN or file_size < HEADER_LEN + 16:
                raise FormatError(f"{path.name}: 文件过短")
            magic = header[:16]
            if magic != KGM_MAGIC and magic != VPR_MAGIC:
                raise FormatError(f"{path.name}: 不是 KGM/VPR 文件")
            audio_offset = int.from_bytes(header[0x10:0x14], "little")
            crypto_version = int.from_bytes(header[0x14:0x18], "little")
            crypto_test = header[0x1C:0x2C]
            if crypto_version == 5:
                src.close()
                data = self._read_file_into_bytearray(path)
                result = self._decode_v5(path, data, bytes(data[:HEADER_LEN]), audio_offset, opts)
                out = Path(out_path)
                with out.open("wb") as fp:
                    fp.write(result.payload)
                return DecodeResult(payload=b"", container=result.container, source=result.source)

            if audio_offset < 0 or audio_offset > file_size:
                raise FormatError(f"{path.name}: 音频偏移非法（{audio_offset}）")
            total = file_size - audio_offset
            if total <= 0:
                Path(out_path).write_bytes(b"")
                return DecodeResult(payload=b"", container="bin", source=f"kgm-v{crypto_version}")

            block_count = (total + BLOCK - 1) // BLOCK
            key_path = Path(opts.kgm_key or DEFAULT_KEY_PATH)
            pub_key = _load_pub_key(key_path, block_count)
            if block_count > len(pub_key):
                raise FormatError(f"{path.name}: 公钥耗尽（文件过大或损坏）")

            own_key = crypto_test + b"\x00"
            own_tables = [
                bytes(_scramble(v ^ own_key[idx]) for v in range(256))
                for idx in range(OWN_KEY_LEN)
            ]
            mask_tables = [
                bytes(_scramble(v ^ MEND_TABLE[rel]) for v in range(256))
                for rel in range(BLOCK * OWN_KEY_LEN)
            ]

            group_stride = BLOCK * OWN_KEY_LEN  # 272
            chunk_groups = 15360  # 约 4 MB 一组，整数个 272 字节
            total_groups = (total + group_stride - 1) // group_stride
            container = None
            src.seek(audio_offset)
            with Path(out_path).open("wb") as dst:
                for base_group in range(0, total_groups, chunk_groups):
                    want = min(chunk_groups * group_stride, total - base_group * group_stride)
                    data = bytearray(want)
                    view = memoryview(data)
                    got = 0
                    while got < want:
                        r = src.readinto(view[got:])
                        if not r:
                            break
                        got += r
                    if got != want:
                        raise FormatError(f"{path.name}: 文件读取不完整")
                    full_groups, rem = divmod(got, group_stride)
                    for rel in range(group_stride):
                        n = full_groups + (1 if rel < rem else 0)
                        if n <= 0:
                            continue
                        start = 17 * base_group + (rel // BLOCK)
                        pub_slice = pub_key[start : start + 17 * n : 17]
                        cipher = bytes(data[rel::group_stride])
                        transformed = cipher.translate(own_tables[rel % OWN_KEY_LEN])
                        masked = pub_slice.translate(mask_tables[rel])
                        plain = int.from_bytes(transformed, "little") ^ int.from_bytes(masked, "little")
                        data[rel::group_stride] = plain.to_bytes(n, "little")
                    if container is None:
                        container = sniff_container(bytes(data[:64]))
                    dst.write(data)

            return DecodeResult(
                payload=b"",
                container=container or "bin",
                source=f"kgm-v{crypto_version}",
            )

    def _decode_v5(
        self, path: Path, data: bytes, header: bytes, audio_offset: int, opts: DecodeOptions
    ) -> DecodeResult:
        """KGG / KGM v5：头部 0x44 处是 audio_hash 长度，0x48 起是 audio_hash 字符串。"""
        hash_len = int.from_bytes(header[0x44:0x48], "little")
        if hash_len == 0 or hash_len > 0x100 or len(data) < 0x48 + hash_len:
            raise FormatError(f"{path.name}: KGG(v5) 头部损坏（audio_hash 长度非法）")
        audio_hash = header[0x48 : 0x48 + hash_len].decode("ascii", "replace")
        if audio_offset < 0x48 + hash_len or audio_offset > len(data):
            raise FormatError(f"{path.name}: KGG(v5) 音频偏移非法（{audio_offset}）")

        db_path = Path(opts.kgg_db) if opts.kgg_db else default_kgg_db_path()
        if db_path is None:
            raise KeyError_(
                f"{path.name}: KGG(v5) 需要酷狗客户端密钥库 KGMusicV3.db"
                "（默认位置 %APPDATA%\\KuGou8\\KGMusicV3.db 不存在，可用 --kgg-db 指定）"
            )
        if not db_path.is_file():
            raise KeyError_(f"{path.name}: 找不到酷狗密钥库: {db_path}")
        try:
            keys = load_key_map(db_path)
        except Exception as exc:
            raise FormatError(f"{path.name}: 读取酷狗密钥库失败（{db_path}）: {exc}") from exc

        ekey = keys.get(audio_hash)
        if not ekey:
            raise KeyError_(
                f"{path.name}: 密钥库中没有这首歌的密钥（audio_hash={audio_hash}）；"
                "请在同一台电脑的酷狗客户端里播放一次该文件后再试"
            )
        try:
            master = derive_master_key(ekey.encode("latin-1"))
            stream = make_qmc2_stream(master)
        except Exception as exc:
            raise KeyError_(f"{path.name}: 密钥库里的 ekey 无效: {exc}") from exc

        payload = stream.decrypt(data[audio_offset:])
        return DecodeResult(payload=payload, container=sniff_container(payload[:64]), source="kgm-v5")
