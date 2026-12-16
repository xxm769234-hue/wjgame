import argparse
import hashlib
import io
import json
from pathlib import Path
import struct


def cstring(stream):
    value = bytearray()
    while True:
        part = stream.read(1)
        if part in (b'', b'\0'):
            return bytes(value)
        value.extend(part)


def decompress(data, expected, flags):
    compression = flags & 63
    if compression == 0:
        assert len(data) == expected
        return data
    assert compression in (2, 3), compression
    output = bytearray()
    position = 0
    while position < len(data):
        token = data[position]
        position += 1
        literals = token >> 4
        if literals == 15:
            while True:
                extension = data[position]
                position += 1
                literals += extension
                if extension != 255:
                    break
        output.extend(data[position:position + literals])
        position += literals
        if position == len(data):
            break
        offset = struct.unpack_from('<H', data, position)[0]
        position += 2
        length = (token & 15) + 4
        if (token & 15) == 15:
            while True:
                extension = data[position]
                position += 1
                length += extension
                if extension != 255:
                    break
        assert 0 < offset <= len(output)
        while length:
            count = min(offset, length)
            start = len(output) - offset
            output.extend(output[start:start + count])
            length -= count
    assert len(output) == expected, (len(output), expected)
    return bytes(output)


parser = argparse.ArgumentParser()
parser.add_argument('release', type=Path)
parser.add_argument('staging', type=Path)
args = parser.parse_args()
report = json.loads((args.release / 'verified-split.json').read_text(encoding='utf-8'))
data = (args.release / 'cdn' / report['activeStartupFile']).read_bytes()
assert data.startswith(b'UnityWebData1.0\0')
header = struct.unpack_from('<I', data, 16)[0]
position = 20
archives = {}
while position < header:
    offset, size, length = struct.unpack_from('<III', data, position)
    position += 12
    name = data[position:position + length].decode()
    position += length
    archives[name] = data[offset:offset + size]
stream = io.BytesIO(archives['data.unity3d'])
assert cstring(stream) == b'UnityFS'
version = struct.unpack('>I', stream.read(4))[0]
cstring(stream)
cstring(stream)
archive_size, compressed_size, raw_size, flags = struct.unpack('>QIII', stream.read(20))
assert archive_size == len(archives['data.unity3d'])
if version >= 7:
    stream.seek((stream.tell() + 15) & ~15)
if flags & 128:
    data_position = stream.tell()
    stream.seek(archive_size - compressed_size)
else:
    data_position = stream.tell() + compressed_size
block_info = io.BytesIO(decompress(stream.read(compressed_size), raw_size, flags))
block_info.read(16)
block_count = struct.unpack('>I', block_info.read(4))[0]
blocks = [struct.unpack('>IIH', block_info.read(10)) for unused in range(block_count)]
stream.seek((data_position + 15) & ~15 if flags & 512 else data_position)
unpacked = b''.join(decompress(stream.read(compressed), raw, block_flags) for raw, compressed, block_flags in blocks)
api = args.staging / 'Assets/_Imported/weijun-game-project/Assets/Resources/ApiConfig.json'
settings = args.staging / 'Assets/ContentBootstrap/Resources/GameContentSettings.json'
catalog = args.staging / 'Assets/ContentBootstrap/Resources/GameContentCatalog.json'
for path in (api, settings, catalog):
    assert path.read_bytes() in unpacked, 'Serialized source differs: ' + str(path)
catalog_bytes = catalog.read_bytes()
assert catalog_bytes == (args.release / 'cdn/catalog.json').read_bytes()
api_config = json.loads(api.read_text(encoding='utf-8-sig'))
assert api_config['productionBaseUrl'] == 'https://api.shuyumengxing.com/api'
loading_theme = args.staging / 'Assets/_Project/Resources/ContentLoadingTheme.asset'
if loading_theme.is_file():
    assert b'ContentLoadingTheme' in unpacked, 'Custom loading theme is missing from startup resources'
    assert b'ProgressTrack' in unpacked, 'Custom loading progress artwork is missing from startup resources'
result = {
    'unityArchiveVersion': version,
    'decompressedUnityAssetBytes': len(unpacked),
    'serializedApiConfigMatchesStaging': True,
    'serializedContentSettingsMatchesStaging': True,
    'embeddedCatalogMatchesCdnCatalog': True,
    'embeddedCatalogSha256': hashlib.sha256(catalog_bytes).hexdigest(),
    'serializedClientVersionCode': api_config['clientVersionCode'],
    'embeddedLoadingThemeVerified': loading_theme.is_file(),
}
(args.release / 'startup-validation.json').write_text(json.dumps(result, indent=2) + '\n', encoding='utf-8')
print(json.dumps(result, indent=2))
