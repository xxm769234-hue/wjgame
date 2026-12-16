import argparse
import difflib
from pathlib import Path
import uuid

from PIL import Image
import yaml

ROOT = Path(__file__).resolve().parents[2]


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--metadata-patch', action='store_true')
    args = parser.parse_args()
    output = ROOT / 'Assets/_Project/Resources/UI/RolePortraitPreviews'
    atlas_root = ROOT / 'Assets/_Project/Art/AnimationLibrary/BossPortrait20261204'
    patch = ['*** Begin Patch']
    folder = output.with_suffix('.meta')
    folder_text = 'fileFormatVersion: 2\nguid: ' + uuid.uuid5(uuid.NAMESPACE_URL, 'bookdream/portrait-previews').hex + '\nfolderAsset: yes\nDefaultImporter:\n  externalObjects: {}\n  userData: \n  assetBundleName: \n  assetBundleVariant: \n'
    metadata = [(folder, folder_text)]
    for sequence_path in sorted((ROOT / 'Assets/_Project/Resources/UI/RolePortraitAnimations').glob('*.asset')):
        body = yaml.safe_load('\n'.join(sequence_path.read_text(encoding='utf-8').splitlines()[3:]))['MonoBehaviour']
        reference = body['frames'][0]
        for atlas_meta in (atlas_root / sequence_path.stem).glob('*.png.meta'):
            data = yaml.safe_load(atlas_meta.read_text(encoding='utf-8'))
            if data['guid'] != reference['guid']:
                continue
            importer = data['TextureImporter']
            sprite = next(item for item in importer['spriteSheet']['sprites'] if item['internalID'] == reference['fileID'])
            rect = sprite['rect']
            if not args.metadata_patch:
                output.mkdir(parents=True, exist_ok=True)
                with Image.open(str(atlas_meta)[:-5]) as picture:
                    picture.crop((rect['x'], picture.height-rect['y']-rect['height'], rect['x']+rect['width'], picture.height-rect['y'])).save(output / (sequence_path.stem+'.png'))
            importer['spriteMode'] = 1
            importer['spriteMeshType'] = 1
            importer['alignment'] = 9
            importer['spritePivot'] = sprite['pivot']
            importer['spriteSheet']['sprites'] = []
            importer['spriteSheet']['nameFileIdTable'] = {}
            importer['spriteSheet']['spriteID'] = uuid.uuid5(uuid.NAMESPACE_URL, 'bookdream/portrait-preview-sprite/'+sequence_path.stem).hex
            importer['internalIDToNameTable'] = []
            data['guid'] = uuid.uuid5(uuid.NAMESPACE_URL, 'bookdream/portrait-preview/'+sequence_path.stem).hex
            metadata.append((output / (sequence_path.stem+'.png.meta'), yaml.safe_dump(data, sort_keys=False)))
            break
        else:
            raise RuntimeError('Missing first frame: '+sequence_path.stem)
    if args.metadata_patch:
        for path, new in metadata:
            relative = path.relative_to(ROOT).as_posix()
            if path.exists():
                old = path.read_text(encoding='utf-8')
                changes = list(difflib.unified_diff(old.splitlines(),new.splitlines(),n=3))[2:]
                if changes: patch.extend(['*** Update File: '+relative]+['@@' if line.startswith('@@') else line for line in changes])
            else:
                patch.extend(['*** Add File: '+relative]+['+'+line for line in new.splitlines()])
        patch.append('*** End Patch')
        print('\n'.join(patch))
    else:
        print('Exported 8 previews from the exact first animation frame. Apply --metadata-patch for metadata.')


if __name__ == '__main__':
    main()
