import numpy as np, pathlib, subprocess, zipfile, re, struct,zlib, json
p=pathlib.Path.cwd(); stage=p/'Logs/HQTextureDownloads'; out=stage/'Derived4K'; out.mkdir(exist_ok=True)
n=2048

def src(id,kind):
    b=zipfile.ZipFile(stage/(id+'.zip')).read(f'{id}_2K-JPG_{kind}.jpg')
    raw=subprocess.run(['ffmpeg','-v','error','-f','mjpeg','-i','pipe:0','-frames:v','1','-vf','scale=2048:2048','-f','rawvideo','-pix_fmt','rgb24','pipe:1'],input=b,stdout=subprocess.PIPE,check=True).stdout
    return np.frombuffer(raw,dtype=np.uint8).reshape(n,n,3).astype(np.float32)/255

def luminance(rgb): return rgb@np.array([.2126,.7152,.0722],dtype=np.float32)
def norm(v):
    lo,hi=np.percentile(v,[3,97]);return np.clip((v-lo)/max(.025,hi-lo),0,1)
def pack(name,a,flip=False):
    a=np.clip(np.round(a*255),0,255).astype(np.uint8); a=np.flipud(a) if flip else a
    if len(a.shape)==2:a=a[:,:,None]
    h,w,c=a.shape; mode={1:0,2:4,3:2,4:6}[c]
    def chunk(tag,data):return struct.pack('!I',len(data))+tag+data+struct.pack('!I',zlib.crc32(tag+data)&0xffffffff)
    # Sub filter produces small lossless PNGs from photo detail assets.
    prev=np.zeros_like(a);prev[:,1:]=a[:,:-1];f=(a-prev).reshape(h,w*c)
    scan=np.concatenate((np.ones((h,1),dtype=np.uint8),f),axis=1)
    path=out/(name+'.png');path.write_bytes(b'\x89PNG\r\n\x1a\n'+chunk(b'IHDR',struct.pack('!2I5B',w,h,8,mode,0,0,0))+chunk(b'IDAT',zlib.compress(scan.tobytes(),6))+chunk(b'IEND',b''));print(path.name,path.stat().st_size,flush=True)

def unity_asset(file):
    s=file.read_text();w=int(re.search(r'm_Width: (\d+)',s)[1]);h=int(re.search(r'm_Height: (\d+)',s)[1]); assert 'm_TextureFormat: 4' in s
    m=re.search(r'(?:_typelessdata|image data): ([0-9a-fA-F]{100,})',s);assert m,file
    return np.frombuffer(bytes.fromhex(m[1]),dtype=np.uint8)[:w*h*4].reshape(h,w,4).astype(np.float32)/255

def resize_tile(a,s):
    # Bilinear with edge clamp; preserve each isolated palette slot and its UV padding.
    h,w=a.shape[:2];x=np.clip(np.linspace(0,w-1,s),0,w-1);y=np.clip(np.linspace(0,h-1,s),0,h-1);x0=x.astype(int);y0=y.astype(int);x1=np.minimum(x0+1,w-1);y1=np.minimum(y0+1,h-1);fx=(x-x0)[None,:,None];fy=(y-y0)[:,None,None]
    return (a[y0[:,None],x0]*(1-fx)+a[y0[:,None],x1]*fx)*(1-fy)+(a[y1[:,None],x0]*(1-fx)+a[y1[:,None],x1]*fx)*fy

colors={}; normals={}; rough={}
for key in ['Ground037','Ground012','Concrete032','Asphalt032','Metal037']:
    colors[key]=norm(luminance(src(key,'Color'))); normals[key]=src(key,'NormalGL'); rough[key]=luminance(src(key,'Roughness')); print(key,flush=True)
# Original atlas texel coordinates, emission assignment, glass and lamps retained.
root=p/'Assets/Art/Battlefield'
for label,basepath,maskpath,classes in [('Frontier',root/'Patina.asset',root/'Surface.asset',{**{i:'Metal037' for i in [1,2,3,4,7,8,9,13]},**{i:'Concrete032' for i in [5,6,14,15,19,20,21,22,23,24,25]},**{i:'Asphalt032' for i in [16,17]},**{i:'Ground012' for i in [26,27]},**{i:'Ground037' for i in [28,29,30,31]}}),('Settlement',root/'Settlement/Facades.asset',root/'Settlement/Surfaces.asset',{**{i:'Metal037' for i in [0,1,2,3,5,7,8,9,10,11,15,23]},**{i:'Concrete032' for i in [4,6,16,17,18,19,21,22,31]},**{i:'Ground037' for i in [24,25,26,27]}})]:
    base=unity_asset(basepath); old=unity_asset(maskpath);h,w=base.shape[:2];tile=w//8; size=512
    albedo=np.zeros((4*size,8*size,4),np.float32); mask=np.zeros_like(albedo);normal=np.ones_like(albedo[:,:,:3]);normal[:,:,:2]=.5
    for i in range(32):
        j,k=divmod(i,8);sl=(slice(j*size,(j+1)*size),slice(k*size,(k+1)*size));orig=base[j*tile:(j+1)*tile,k*tile:(k+1)*tile];origMask=old[j*tile:(j+1)*tile,k*tile:(k+1)*tile];al=resize_tile(orig,size); ma=resize_tile(origMask,size); key=classes.get(i)
        if key:
            # Rebuild from original 2K source, not a resized 2K atlas. 512px per tile; preserve UV and trim.
            cc=resize_tile(np.flipud(colors[key])[...,None],size)[...,0];nn=resize_tile(np.flipud(normals[key]),size);rr=resize_tile(np.flipud(rough[key])[...,None],size)[...,0]
            al[:,:,:3]*=(.70+.60*cc)[...,None];ma[:,:,3]=.62*ma[:,:,3]+.38*(1-rr)
            normal[sl]=.5+(.65*(nn-.5));normal[sl][:,:,2]=1
        albedo[sl]=al;mask[sl]=ma
    pack(label+'Albedo',albedo[:,:,:3],True);pack(label+'Mask',mask,True);pack(label+'Normal',normal,True)

# Actual full-colour photographic surfaces, with wrapped borders between atlas cells.
# Shader samples with explicit unwrapped gradients; bottom left grass, bottom right soil,
# upper left concrete/rock; upper right repeats soil to avoid an uninitialized mip.
colorAtlas=np.zeros((4096,4096,3),np.float32)
for i,key in enumerate(['Ground037','Ground012','Concrete032','Ground012']):
    rgb=src(key,'Color')
    linear=np.where(rgb<=.04045,rgb/12.92,((rgb+.055)/1.055)**2.4)
    print(key,'linearMean',linear.mean(axis=(0,1)),flush=True)
    tile=resize_tile(np.flipud(rgb),2032)
    tile=np.pad(tile,((8,8),(8,8),(0,0)),mode='wrap')
    j,k=divmod(i,2);colorAtlas[j*2048:(j+1)*2048,k*2048:(k+1)*2048]=tile
pack('GroundColorAtlas',colorAtlas,True)
