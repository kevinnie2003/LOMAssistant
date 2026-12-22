"""打发布包：把 release/pkg 打成 LOMAssistant.zip、release/咖啡伴侣 vX.Y.Z.zip 和不带安装器的 LOMAssistant-NoInstaller.zip
（release/ 里另存一份「咖啡伴侣 vX.Y.Z 无安装器.zip」，发群用）。

用法（仓库根目录）：python -I -X utf8 tools/pack.py 2.8.3 [--new-installer]
事先要编译好 Mod（./build.sh），并把 bin/LOMAssistant.dll 复制到 release/pkg/BepInEx/plugins/LOMAssistant/。
release/ 和仓库在同一个上级文件夹里。

安装器每次发版都用同一个文件（release/installer/ 里存的那份），不重新编译：杀毒软件和 SmartScreen 按文件记信誉，
文件不变，下载、运行的次数才能一直累积。只有安装器代码改了，才先 ./Installer/build-installer.sh，
再加 --new-installer 把新编译的换进去（信誉从头开始）。
"""
import hashlib
import os
import shutil
import subprocess
import sys
import zipfile

repo = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
base = os.path.dirname(repo)
version = sys.argv[1]
new_installer = '--new-installer' in sys.argv[2:]
root = os.path.join(base, 'release', 'pkg')

INSTALLER = '咖啡伴侣安装器 Installer.exe'
# 说明文件：每次从各语言 README 生成，内容和 README 一致
MANUALS = [
    ('README.md', '使用说明.txt'),
    ('README.zh-Hant.md', '使用說明.txt'),
    ('README.ja.md', '説明書（日本語）.txt'),
    ('README.ko.md', '설명서 (한국어).txt'),
    ('README.en.md', 'Readme (English).txt'),
]

# 旧文件名的安装器、说明不要留在包里
for old in ['咖啡伴侣安装器.exe']:
    if os.path.exists(os.path.join(root, old)):
        os.remove(os.path.join(root, old))

# 安装器用 release/installer/ 里固定的那份；还没有、或加了 --new-installer 时，才换成 Installer/bin 里新编译的
frozen = os.path.join(base, 'release', 'installer', INSTALLER)
if new_installer or not os.path.exists(frozen):
    os.makedirs(os.path.dirname(frozen), exist_ok=True)
    shutil.copyfile(os.path.join(repo, 'Installer', 'bin', INSTALLER), frozen)
    print('installer: replaced with the new build')
shutil.copyfile(frozen, os.path.join(root, INSTALLER))
print('installer sha256', hashlib.sha256(open(frozen, 'rb').read()).hexdigest())

# 更新内容随 Mod 放进包里：安装器没联网时从这里读（安装器自己不带，见 Installer.cs 的 PayloadChangelog）
plugin = os.path.join(root, 'BepInEx', 'plugins', 'LOMAssistant')
for name in ['CHANGELOG.md', 'CHANGELOG.zh-Hant.md', 'CHANGELOG.en.md', 'CHANGELOG.ja.md', 'CHANGELOG.ko.md']:
    shutil.copyfile(os.path.join(repo, name), os.path.join(plugin, name))
for readme, manual in MANUALS:
    subprocess.run([sys.executable, '-I', '-X', 'utf8', os.path.join(repo, 'tools', 'readme-to-txt.py'),
                    os.path.join(repo, readme), os.path.join(root, manual)], check=True)
# 不带安装器的包用的说明：安装一节不叫人双击安装器（生成到 release/pkg-noinstaller，只放说明）
noinst = os.path.join(base, 'release', 'pkg-noinstaller')
os.makedirs(noinst, exist_ok=True)
for readme, manual in MANUALS:
    subprocess.run([sys.executable, '-I', '-X', 'utf8', os.path.join(repo, 'tools', 'readme-to-txt.py'),
                    os.path.join(repo, readme), os.path.join(noinst, manual), '--no-installer'], check=True)

out = os.path.join(base, 'LOMAssistant.zip')
with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED) as z:
    for top in ['.doorstop_version', 'changelog.txt', 'doorstop_config.ini', 'winhttp.dll'] + [m for _, m in MANUALS] + [INSTALLER]:
        z.write(os.path.join(root, top), top)
    for d, dirs, files in os.walk(os.path.join(root, 'BepInEx')):
        dirs.sort()
        rel = os.path.relpath(d, root).replace(os.sep, '/')
        if not files and not dirs:
            z.writestr(rel + '/', '')
        for f in sorted(files):
            z.write(os.path.join(d, f), rel + '/' + f)
shutil.copyfile(out, os.path.join(base, 'release', '咖啡伴侣 v' + version + '.zip'))

# 不带安装器 exe 的包：传 Nexus（会把含 exe 的上传自动隔离）、GitHub，也发 QQ 群，说明换成不带安装器的版本，其余和完整包一样
nexus = os.path.join(base, 'LOMAssistant-NoInstaller.zip')
manual_names = {m for _, m in MANUALS}
with zipfile.ZipFile(out) as src, zipfile.ZipFile(nexus, 'w', zipfile.ZIP_DEFLATED) as dst:
    for item in src.infolist():
        if item.filename.endswith('.exe'):
            continue
        if item.filename in manual_names:
            dst.writestr(item, open(os.path.join(noinst, item.filename), 'rb').read())
        else:
            dst.writestr(item, src.read(item.filename))
shutil.copyfile(nexus, os.path.join(base, 'release', '咖啡伴侣 v' + version + ' 无安装器.zip'))
print('no-installer zip', os.path.getsize(nexus), 'bytes')

# release 文件夹只留这一版的压缩包（网盘上的旧包不动）
for f in os.listdir(os.path.join(base, 'release')):
    if f.endswith('.zip') and f not in ('咖啡伴侣 v' + version + '.zip', '咖啡伴侣 v' + version + ' 无安装器.zip'):
        os.remove(os.path.join(base, 'release', f))
        print('removed old', f)

# GitHub 上单独提供的安装器（英文文件名）
shutil.copyfile(os.path.join(root, INSTALLER), os.path.join(base, 'LOMAssistant-Installer.exe'))

z = zipfile.ZipFile(out)
print(len(z.infolist()), 'entries')
for i in z.infolist():
    if i.filename.endswith(('LOMAssistant.dll', '.txt', '.exe')):
        print(i.filename, i.file_size, i.date_time)
