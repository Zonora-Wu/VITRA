from pathlib import Path
import re,math,html,subprocess
root=Path(__file__).resolve().parents[1]
out=root/'Textures'
art=['''<style>@font-face{font-family:sm;src:url("../../smiley-sans-v2.0.1/SmileySans-Oblique.ttf")} body{margin:0;background:#0a0c10}text{font-family:sm,Arial;fill:#f7f8ff;text-anchor:middle;dominant-baseline:central}</style><svg width="3840" height="2160" viewBox="0 0 310 174.375">
<defs><linearGradient id="sky" x2=".8" y2="1"><stop stop-color="#354451"/><stop offset=".35" stop-color="#131820"/><stop offset="1" stop-color="#07090c"/></linearGradient><linearGradient id="album" x2="1" y2="1"><stop stop-color="#fcc48f"/><stop offset=".45" stop-color="#bb5942"/><stop offset="1" stop-color="#282448"/></linearGradient></defs><rect width="310" height="175" fill="url(#sky)"/>''']
def txt(x,y,t,size,opacity=1):
    art.append(f'<text x="{x}" y="{y}" font-size="{size}" opacity="{opacity}">{html.escape(t)}</text>')
def path(d,w=.5):
    art.append(f'<path d="{d}" stroke="white" stroke-linecap="round" stroke-linejoin="round" fill="none" stroke-width="{w}"/>')
rows=re.findall(r'Row\(\d,@?"([^"]+)"',(root.parent/'Layout.cs').read_text('utf-8-sig'))
count=0
for i,row in enumerate(rows):
    a=0
    for key in row.split():
        name,_,u=key.partition(':')
        u=float(u or 1)
        x=155+(a+u/2-8)*19.05
        y=118.0375+(i-2.5)*19.05
        a+=u
        count+=1
        if name=='Space':path(f'M{x-7} {y-.8}v1.6h14v-1.6',.4)
        elif name in '←↑↓→':
            art.append(f'<g transform="translate({x} {y}) rotate({90*"→↓←↑".index(name)})">')
            path('M-2.4 0H2.4M.4 -2L2.4 0 .4 2')
            art.append('</g>')
        else:txt(x,y,name,5.5 if len(name)==1 else 3.6)
    assert a==16
assert count==84
path('M7 4V8 M11 4L8 6 11 8Z M16 4V8 M18 4V8 M23 4L26 6 23 8Z M27 4V8')
txt(43,6,'Afterglow',3.5)
txt(155,6,'Codex     /     VITRA    ·    82%     /     00:24',3.6)
path('M265 5h1l2-1.7v5.4L266 7h-1Z M270 4.4q1.4 1.6 0 3.2 M276 5q3-3 6 0 M277 6.4q2-2 4 0 M278.7 7.8h.6 M287 4h7v4h-7Z M295 5.5v1')
txt(301,6,'10:08',3.4)
art.append('<path d="M6 11H304" stroke="white" opacity=".22" stroke-width=".15"/>')
for x,n in [(23,'10'),(53,'08')]:
    art.append(f'<rect x="{x-14}" y="19" width="28" height="26" rx="2" fill="#ebeef4" opacity=".14"/>')
    txt(x,31.5,n,21)
    art.append(f'<path d="M{x-14} 32h28" stroke="#14191f" stroke-width=".55"/>')
txt(38,50,'MON     /     DEC  21',3.5)
art.append('<circle cx="108" cy="34" r="19.5" fill="#07080b" stroke="#96989a" stroke-width=".22"/>')
for i in range(22):
    art.append(f'<circle cx="108" cy="34" r="{9+i*.46}" fill="none" stroke="white" opacity="{.06+.07*math.sin(i*.36)**2}" stroke-width=".15"/>')
art.append('<circle cx="108" cy="34" r="8.6" fill="url(#album)"/><circle cx="108" cy="34" r="1.1" fill="#16161a"/>')
txt(174,22,'Afterglow',6.5)
txt(174,29,'VITRA    /    Studio Sessions',3.3,.72)
path('M167 42v5 M171 42v5 M154 42v5 M159 42l-4 2.5 4 2.5Z M179 42l4 2.5-4 2.5Z M184 42v5',.8)
art.append('<path d="M137 36h76" stroke="white" stroke-width=".6" opacity=".28"/><path d="M137 36h30" stroke="white" stroke-width=".65"/><circle cx="167" cy="36" r="1" fill="white"/>')
txt(141,44,'1:42',3.2)
txt(209,44,'4:18',3.2)
for i,(n,p,c) in enumerate([('CPU',32,'#fff'),('GPU',58,'#9fcaf8'),('RAM',74,'#b6b0ef')]):
    r=18-i*3
    art.append(f'<g transform="translate(251 34) rotate(-90)" fill="none" stroke-width="1.65" stroke="{c}"><circle r="{r}" opacity=".18"/><circle r="{r}" pathLength="100" stroke-dasharray="{p} 100" stroke-linecap="round"/></g>')
    txt(282,25+i*9,n,3.6,.8)
    txt(297,25+i*9,str(p)+'%',4.5)
txt(251,34,'32%',6)
f=out/'VITRA_panel.html'
f.write_text('<!doctype html><meta charset="utf-8">'+''.join(art)+'</svg>',encoding='utf8')
subprocess.run(['C:/Program Files/Google/Chrome/Application/chrome.exe','--headless','--disable-gpu','--disable-background-networking','--user-data-dir='+str(Path.home()/'AppData/Local/Temp/VITRA_panel_render'),'--hide-scrollbars','--window-size=3840,2160','--force-device-scale-factor=1','--virtual-time-budget=1500','--screenshot='+str(out/'VITRA_panel.png'),f.as_uri()],check=True)

