from pathlib import Path
import os, shutil
root = Path(__file__).resolve().parents[1]
folder = root / 'artifacts/windows/notices'
folder.mkdir(exist_ok=True, parents=True)
nuget = Path(os.environ.get('NUGET_PACKAGES',Path.home()/'.nuget/packages'))
for name in ('microsoft.netcore.app.runtime.win-x64','microsoft.windowsdesktop.app.runtime.win-x64','microsoft.aspnetcore.app.runtime.win-x64','qrcoder'):
    package = nuget/name
    versions = sorted([d for d in package.iterdir() if d.is_dir() and d.name.replace('.','').isdigit() and (name=='qrcoder' or d.name.startswith('10.'))],key=lambda d:tuple(map(int,d.name.split('.'))))
    for file in versions[-1].iterdir():
        if file.name.upper().startswith(('LICENSE','THIRD-PARTY-NOTICES')):
            shutil.copyfile(file,folder/(name+'-'+file.name))
shutil.copyfile(root/'mobile/app/src/main/assets/Apache-2.0.txt',folder/'Apache-2.0.txt')
shutil.copyfile(root/'THIRD_PARTY.md',folder/'THIRD_PARTY.md')
