import re
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
DOC = Path('C:/Users/KMYF/Documents/xwechat_files/wxid_2t3zniq9d4no22_d982/msg/file/2026-12/weijun-game-project-接口文档(3).md')


def meta(path):
    location = Path(str(path) + '.meta')
    if not location.exists():
        location.write_text('fileFormatVersion: 2\nguid: ' + uuid.uuid4().hex + '\n', encoding='utf-8')
    return re.search(r'guid: (\w+)', location.read_text(encoding='utf-8')).group(1)


def main():
    rows = re.findall(r'^\| [^|]+ \| `([^`]+)` \| ([^|]+) \|$', DOC.read_text(encoding='utf-8').split('### 75.2')[1].split('### 75.3')[0], re.M)
    assert len(rows) == 30
    script = ROOT / 'Assets/_Project/Scripts/Content/EquipmentAssetIcons.cs'
    script_guid = meta(script)
    lines = ['%YAML 1.1', '%TAG !u! tag:unity3d.com,2011:', '--- !u!114 &11400000', 'MonoBehaviour:',
             '  m_ObjectHideFlags: 0', '  m_CorrespondingSourceObject: {fileID: 0}', '  m_PrefabInstance: {fileID: 0}',
             '  m_PrefabAsset: {fileID: 0}', '  m_GameObject: {fileID: 0}', '  m_Enabled: 1', '  m_EditorHideFlags: 0',
             '  m_Script: {fileID: 11500000, guid: ' + script_guid + ', type: 3}', '  m_Name: EquipmentAssetIcons',
             '  m_EditorClassIdentifier:', '  bindings:']
    for key, relative in rows:
        path = ROOT / 'Assets/_Project/Art/UI/装备图标' / relative.strip()
        assert path.is_file(), path
        lines += ['  - key: ' + key, '    sprite: {fileID: 21300000, guid: ' + meta(path) + ', type: 3}']
    fallback = ROOT / 'Assets/_Project/Resources/IdleAdventureUI/Afk/RewardIconGray.png'
    lines += ['  defaultIcon: {fileID: 21300000, guid: ' + meta(fallback) + ', type: 3}']
    target = ROOT / 'Assets/_Project/Resources/UI/EquipmentAssetIcons.asset'
    target.write_text('\n'.join(lines) + '\n', encoding='utf-8')
    meta(target)
    print('Bound', len(rows), 'equipment icons and fallback')


if __name__ == '__main__':
    main()
