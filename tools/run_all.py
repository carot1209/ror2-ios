# Dịch hàng loạt; nếu HLSLcc sập ở một shader thì ghi lại rồi chạy tiếp.
import subprocess,sys,collections
src,dst,exe=sys.argv[1:4]
man={l.split('\t')[0]:l.rstrip('\n').split('\t')[1:] for l in open(src+'/manifest.tsv',encoding='utf-8')}
todo=[k for k,v in man.items() if v[0] in('progVertex','progFragment')]; st={}
from concurrent.futures import ThreadPoolExecutor
def work(j):
    i,part=j; out={}
    while part:
        lst=f'{dst}/_l{i}.txt'; open(lst,'w',newline='\n').write('\n'.join(part)+'\n')
        try: r=subprocess.run([exe,lst,src,dst],capture_output=True,text=True,errors='replace',timeout=400); so=r.stdout
        except subprocess.TimeoutExpired as e: so=(e.stdout or b'').decode(errors='replace')
        last=None
        for l in so.split('\n'):
            p=l.split()
            if len(p)!=2: continue
            if p[0]=='BEGIN': last=p[1]
            else: out[p[1]]=p[0]; last=None
        if last is None and part[-1] in out: break
        if last is None: last=next(x for x in part if x not in out)
        out[last]='CRASH'; part=part[part.index(last)+1:]
    return out
with ThreadPoolExecutor(8) as ex:
    for o in ex.map(work,[(i,todo[i::8]) for i in range(8)]): st.update(o)
c=collections.Counter(st.values()); print('tong',len(todo),dict(c),'thieu',len(todo)-len(st))
bad=collections.Counter((man[k][1],man[k][0],v) for k,v in st.items() if v!='OK')
print('shader co loi:',len({b[0] for b in bad}),'/',len({v[1] for v in man.values()}))
for k,v in bad.most_common(15): print(v,k)
open(dst+'/status.tsv','w',encoding='utf-8').writelines(f'{k}\t{v}\t'+'\t'.join(man[k])+'\n' for k,v in st.items())
