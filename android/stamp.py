import re,sys
from pathlib import Path
v=sys.argv[1]
if not re.fullmatch(r'\d+\.\d+\.\d+',v):raise ValueError(v)
Path('desktop/release/version.txt').write_text(v+'\n')
p=Path('desktop/src/AssemblyInfo.cs');p.write_text(re.sub(r'(Assembly(?:File)?Version\(")[0-9.]+',lambda m:m[1]+v+'.0',p.read_text()))
