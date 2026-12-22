"""يبني ملفات البيانات: القرآن (عثماني + إملائي + محاذاة الكلمات) والحديث. الاستعمال: build_data.py <مجلد المصادر> <مجلد الناتج>"""
import json,re,sys,gzip,unicodedata as u,collections
S,O=sys.argv[1:3]; ONLY=sys.argv[3] if len(sys.argv)>3 else 'quran hadith'
def ed(e): return {(x['chapter'],x['verse']):x['text'] for x in json.load(open(f'{S}/q_{e}.json'))['quran']}
simple,spelled,haf=ed('quransimple'),ed('quranspelled'),ed('quranuthmanihaf')
val={(x['surah'],x['ayah']):x['text'] for x in json.load(open(f'{S}/npm/quran-validator-1.3.0/package/data/quran-verses.json'))}
names=[c['name'] for c in json.load(open(f'{S}/npm/quran-json-3.1.2/package/dist/quran.json'))]
assert len(val)==len(simple)==len(haf)==6236 and len(names)==114
BAS=4
def strip(t): return ''.join(c for c in t if not u.combining(c) and c not in 'ـۥۦ\u200f\ufeff۞۩ۖۗۘۙۚۛۜ')
def debas(k,t,):
    if k[1]==1 and k[0] not in(1,9):
        w=t.split(' ')
        if strip(w[0]).startswith('بسم') and len(w)>BAS: return ' '.join(w[BAS:])
    return t
simple={k:debas(k,t) for k,t in simple.items()}
val={k:debas(k,t.replace('\ufeff','')) for k,t in val.items()}
MARK=set('ۖۗۘۙۚۛۜ۞۩')
def toks(t): return [w for w in t.split() if not all(c in MARK or u.combining(c) for c in w)]
# --- مقابلة النص العثماني بنص مجمع الملك فهد (هيكل الحروف + الحركات الأساسية)
def canon(t):
    t=''.join(c for c in u.normalize('NFD',t) if c not in MARK and c not in 'ـ\u200f\ufeff ')
    for a,b in {'\u06e1':'\u0652','\u08f0':'\u064b','\u08f1':'\u064c','\u08f2':'\u064d','\u0657':'\u064b','\u065e':'\u064c','\u0656':'\u064d','ى':'ي','\u06df':'','\u06e0':'','\u06ec':'','\u065c':'','\u06e4':'\u0653'}.items(): t=t.replace(a,b)
    return t
def letters(t): return ''.join(c for c in canon(t) if not u.combining(c) and c not in 'ۥۦء')
def harakat(t):
    # فروق ترميز لا فروق نص: الهمزة الممدودة، والتنوين مع ميم الإقلاب
    t=canon(t).replace('ا\u0654\u0653','\u064e\u0654ا')
    for a,b in(('\u064b','\u064e'),('\u064c','\u064f'),('\u064d','\u0650')):
        for m in '\u06e2\u06ed': t=t.replace(a+'\u0651'+m,b+'\u0651'+m).replace('\u0651'+a+m,'\u0651'+b+m).replace(a+m,b+m)
    return ''.join(c for c in re.sub('([\u064e-\u0650])\u0651','\u0651\\1',t) if c in '\u064e\u064f\u0650\u0651' or not u.combining(c) and c not in 'ۥۦء')
d1=[k for k in val if letters(val[k])!=letters(haf[k])]
d2=[k for k in val if harakat(val[k])!=harakat(haf[k])]
print('عثماني مقابل المجمع: اختلاف حروف',len(d1),'اختلاف حركات',len(d2))
for k in (d1[:8]+[x for x in d2 if x not in d1][:8]): print(k,val[k],'\n    ',haf[k])
sl=lambda t:re.sub('[^ء-ي]','',strip(u.normalize('NFC',t)))
d3=[k for k in simple if sl(simple[k])!=sl(debas(k,spelled[k]))]
print('إملائي مقابل ويكي مصدر: اختلاف حروف',len(d3))
for k in d3[:12]: print(k,simple[k],'\n    ',spelled[k])
# --- محاذاة
if 'quran' in ONLY:
    def sk(w):
        w=strip(u.normalize('NFD',w)); return re.sub('[اٱأإآءىيوؤئ]','',w).replace('ة','ت').replace('ه','ه')
    rows=[];bad=0
    for k in sorted(simple):
        U,P=val[k].split(),simple[k].split()
        ui=[i for i,w in enumerate(U) if not all(c in MARK or u.combining(c) for c in w)]
        pi=[i for i,w in enumerate(P) if not all(c in MARK or u.combining(c) for c in w)]
        n,m=len(pi),len(ui); INF=1e9
        from difflib import SequenceMatcher
        def cost(a,b):
            x,y=''.join(sk(P[pi[i]]) for i in a),''.join(sk(U[ui[j]]) for j in b)
            if x==y: return 0
            return 2*(1-SequenceMatcher(None,x,y).ratio())
        D={(0,0):(0,None)}
        for i in range(n+1):
            for j in range(m+1):
                if (i,j)==(0,0): continue
                best=(INF,None)
                for a,b,p in((1,1,0),(2,1,.3),(1,2,.3),(3,1,.6)):
                    if i>=a and j>=b and (i-a,j-b) in D and abs((i-a)-(j-b))<8:
                        c=D[i-a,j-b][0]+p+cost(range(i-a,i),range(j-b,j))
                        if c<best[0]: best=(c,(a,b))
                if best[1]: D[i,j]=best
        if (n,m) not in D: raise SystemExit(f'محاذاة فاشلة {k}')
        if D[n,m][0]>1.5: bad+=1; print('cost',k,D[n,m][0])
        mp=[None]*n;i,j=n,m
        while (i,j)!=(0,0):
            a,b=D[i,j][1]
            for x in range(i-a,i): mp[x]=(ui[j-b],ui[j-1])
            i-=a;j-=b
        rows.append([k[0],k[1],' '.join(U),' '.join(P),pi,[x[0] for x in mp],[x[1] for x in mp]])
    print('محاذاة مشكوك فيها',bad)
    json.dump({'names':names,'rows':rows},gzip.open(f'{O}/quran.json.gz','wt',encoding='utf8',compresslevel=9),ensure_ascii=False,separators=(',',':'))
# --- الحديث
if 'hadith' not in ONLY: sys.exit()
G={'Sahih':'صحيح','Daif':'ضعيف','Hasan':'حسن','Lighairihi':'لغيره','Mauquf':'موقوف','Muquf':'موقوف','Maqtu':'مقطوع','Shadh':'شاذ','Munkar':'منكر','Mawdu':'موضوع','Batil':'باطل','Mursal':'مرسل','Mutawatir':'متواتر','Matn':'المتن'}
def grade(g):
    g=g.strip()
    b,m=re.search(r'Bukhari(?: \((\d+)\))?',g),re.search(r'Muslim(?: \((\d+)\))?',g)
    if 'Agreed Upon' in g or (b and m): return 'صحيح، متفق عليه'
    if b: return 'صحيح، رواه البخاري'
    if m: return 'صحيح، رواه مسلم'
    w=g.split(); out=[]
    if w and w[0] in('Isnaad','Sanad'): out=['إسناده']; w=w[1:]
    very='Very' in w; w=[x for x in w if x!='Very' and x!='Hadith']
    for x in w:
        if x=='Isnaad': out.append('الإسناد')
        elif x in G: out.append(G[x])
        else: return None
    if very: out.append('جدًا')
    return ' '.join(out) or None
B=[('bukhari','صحيح البخاري'),('muslim','صحيح مسلم'),('abudawud','سنن أبي داود'),('tirmidhi','سنن الترمذي'),('nasai','سنن النسائي'),('ibnmajah','سنن ابن ماجه'),('malik','موطأ مالك')]
H=[];unk=collections.Counter()
for bi,(b,nm) in enumerate(B):
    for x in json.load(open(f'{S}/h_{b}.json'))['hadiths']:
        t=re.sub(r'[\u200f\u200e\ufeff\xa0]',' ',x['text']); t=re.sub(r'<[^>]+>',' ',t); t=re.sub(r'\s+([،.:؛؟])',r'\1',re.sub(r'\s+',' ',t)).strip()
        if len(t)<15: continue
        g=None
        for q in x['grades']:
            if q['name'] in('Al-Albani','Salim al-Hilali'):
                g=grade(q['grade']); 
                if not g: unk[q['grade']]+=1
        H.append([bi,int(float(x.get('arabicnumber') or (0 if b=='muslim' else x['hadithnumber']))),t,g or ''])
# صحيح مسلم: ما لم يذكر المصدر رقمه بترقيم عبد الباقي يأخذ رقم جاريه إن اتفقا، وإلا بقي بلا رقم (٠) ولا يُخترع
for i,h in enumerate(H):
    if h[1]==0:
        a=next((H[k][1] for k in range(i-1,-1,-1) if H[k][1]),0); z=next((H[k][1] for k in range(i+1,len(H)) if H[k][1]),0)
        h[1]=-a if a==z else 0
for h in H: h[1]=abs(h[1])
print('بلا رقم',sum(h[1]==0 for h in H))
print('أحاديث',len(H),'أحكام غير مترجمة',sum(unk.values()),unk.most_common(8))
json.dump({'books':[n for _,n in B],'rows':H},gzip.open(f'{O}/hadith.json.gz','wt',encoding='utf8',compresslevel=9),ensure_ascii=False,separators=(',',':'))
