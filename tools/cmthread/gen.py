#!/usr/bin/env python3
# Generates FNA3D/src/FNA3D_CMThread.c: a proxy FNA3D_Device that records calls on the game thread and replays them
# on a render thread that owns the GL (vitaGL) context.
import re, os
H = os.path.expanduser('~/src/FNA3D/src/FNA3D_Driver.h')
s = open(H).read()
a = s.index('struct FNA3D_Device\n{'); b = s.index('\n};', a)
body = re.sub(r'/\*.*?\*/', '', s[a:b], flags=re.S)
fns = []
for ret, name, args in re.findall(r'([A-Za-z_][\w\s\*]*?)\(\*(\w+)\)\((.*?)\);', body, flags=re.S):
    ret = ' '.join(ret.split()); args = [' '.join(x.split()) for x in ' '.join(args.split()).split(',')]
    parsed = []
    for x in args:
        m = re.match(r'(.*?)(\w+)$', x.strip()); t, n = m.group(1).strip(), m.group(2)
        parsed.append((t.replace(' *', '*').replace('* ', '*'), n))
    fns.append((ret, name, parsed))
COPY = {'FNA3D_Rect*', 'FNA3D_Vec4*', 'FNA3D_Viewport*', 'FNA3D_Color*', 'FNA3D_BlendState*', 'FNA3D_DepthStencilState*',
        'FNA3D_RasterizerState*', 'FNA3D_SamplerState*', 'FNA3D_RenderTargetBinding*'}
HANDLE = {'FNA3D_Texture*', 'FNA3D_Buffer*', 'FNA3D_Renderbuffer*', 'FNA3D_Effect*', 'FNA3D_Query*', 'void*', 'MOJOSHADER_effectTechnique*'}
ASYNC = ['SwapBuffers', 'Clear', 'DrawIndexedPrimitives', 'DrawInstancedPrimitives', 'DrawPrimitives', 'SetViewport',
         'SetScissorRect', 'SetBlendFactor', 'SetMultiSampleMask', 'SetReferenceStencil', 'SetBlendState', 'SetDepthStencilState',
         'ApplyRasterizerState', 'VerifySampler', 'VerifyVertexSampler', 'ResolveTarget', 'AddDisposeTexture',
         'AddDisposeRenderbuffer', 'AddDisposeVertexBuffer', 'AddDisposeIndexBuffer', 'AddDisposeQuery', 'QueryBegin',
         'QueryEnd', 'SetEffectTechnique', 'EndPassRestore']
CUSTOM = ['DestroyDevice', 'ApplyVertexBufferBindings', 'SetRenderTargets', 'SetVertexBufferData', 'SetIndexBufferData',
          'ApplyEffect', 'AddDisposeEffect', 'CreateEffect', 'CloneEffect', 'BeginPassRestore', 'ResetBackbuffer']
out = []
W = out.append
ops = []
CACHED = []
for ret, name, args in fns:
    if name in CUSTOM: continue
    a1 = args[1:]  # skip driverData
    proto = ', '.join(['FNA3D_Renderer *driverData'] + [f'{t} {n}' for t, n in a1])
    callargs_real = lambda pre: ', '.join(['P->realData'] + [
        (f'({pre}h_{n} ? &{pre}{n} : NULL)' if t in COPY else f'{pre}{n}') for t, n in a1])
    if name in ASYNC:
        for t, n in a1:
            assert t in COPY or t in HANDLE or '*' not in t, (name, t)
        ops.append(name)
        W(f'typedef struct {{ ' + ' '.join(
            (f'{t[:-1]} {n}; uint8_t h_{n};' if t in COPY else f'{t} {n};') for t, n in a1) + f' int32_t cm_pad; }} CMT_A_{name};')
        W(f'static {ret} CMT_{name}({proto})\n{{\n\tCMT *P = (CMT*) driverData;')
        if name == 'SwapBuffers': W('\tCMT_ThrottleSwap(P);')
        if name == 'SetEffectTechnique': W('\t{ CMT_Eff *e = CMT_EffFind(P, effect); if (e) e->tech = technique; }')
        if name == 'SetMultiSampleMask': W('\tP->shadow_msmask = mask; P->shadow_msmask_ok = 1;')
        if name == 'SetReferenceStencil': W('\tP->shadow_stref = ref; P->shadow_stref_ok = 1;')
        if name == 'SetBlendFactor': W('\tif (blendFactor) { P->shadow_bf = *blendFactor; P->shadow_bf_ok = 1; }')
        W(f'\tCMT_A_{name} *a = (CMT_A_{name}*) CMT_Begin(P, CMT_OP_{name}, sizeof(CMT_A_{name}));')
        for t, n in a1:
            if t in COPY: W(f'\ta->h_{n} = ({n} != NULL); if ({n}) a->{n} = *{n};')
            else: W(f'\ta->{n} = {n};')
        W('\tCMT_EndEx(P, %d);' % (1 if name == 'SwapBuffers' else 0))
        if name == 'SwapBuffers': W('\tCMT_FrameStats(P);')
        W('}')
        W(f'static void CMT_R_{name}(CMT *P, void *v) {{ CMT_A_{name} *a = (CMT_A_{name}*) v; '
          
          + f'P->real.{name}({callargs_real("a->")}); '
          + ('CMT_SwapDone(P); ' if name == 'SwapBuffers' else '') + '}')
    else:
        rv = '' if ret == 'void' else f'{ret} ret;'
        W(f'typedef struct {{ ' + ' '.join(f'{t} {n};' for t, n in a1) + f' {rv} int32_t cm_pad; }} CMT_S_{name};')
        call = 'P->real.%s(%s)' % (name, ', '.join(['P->realData'] + [f'a->{n}' for t, n in a1]))
        W(f'static void CMT_SR_{name}(CMT *P, void *v) {{ CMT_S_{name} *a = (CMT_S_{name}*) v; '
          + (f'{call};' if ret == 'void' else f'a->ret = {call};') + ' }')
        W(f'static {ret} CMT_{name}({proto})\n{{\n\tCMT *P = (CMT*) driverData;\n\tCMT_S_{name} a;\n\tSDL_zero(a);')
        for t, n in a1: W(f'\ta.{n} = {n};')
        CACHE0 = {'GetBackbufferSurfaceFormat','GetBackbufferDepthFormat','GetBackbufferMultiSampleCount','SupportsDXT1','SupportsS3TC','SupportsBC7','SupportsHardwareInstancing','SupportsNoOverwrite','SupportsSRGBRenderTargets'}
        if name in CACHE0:
            W(f'\tif (P->cache_{name}_ok) return P->cache_{name};')
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
            W(f'\tP->cache_{name} = a.ret; P->cache_{name}_ok = 1;')
            CACHED.append((ret, name))
        elif name == 'GetBackbufferSize':
            W('\tif (P->cache_bbsize_ok) { *w = P->cache_bbw; *h = P->cache_bbh; return; }')
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
            W('\tP->cache_bbw = *w; P->cache_bbh = *h; P->cache_bbsize_ok = 1;')
        elif name == 'GetMaxTextureSlots':
            W('\tif (P->cache_slots_ok) { *textures = P->cache_tex; *vertexTextures = P->cache_vtex; return; }')
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
            W('\tP->cache_tex = *textures; P->cache_vtex = *vertexTextures; P->cache_slots_ok = 1;')
        elif name in ('GetMultiSampleMask', 'GetReferenceStencil'):
            f = 'msmask' if name == 'GetMultiSampleMask' else 'stref'
            W(f'\tif (P->shadow_{f}_ok) return P->shadow_{f};')
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
            W(f'\tP->shadow_{f} = a.ret; P->shadow_{f}_ok = 1;')
        elif name == 'GetBlendFactor':
            W('\tif (P->shadow_bf_ok) { *blendFactor = P->shadow_bf; return; }')
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
            W('\tP->shadow_bf = *blendFactor; P->shadow_bf_ok = 1;')
        else:
            W(f'\tCMT_Sync(P, CMT_SR_{name}, &a, "{name}");')
        if ret != 'void': W('\treturn a.ret;')
        W('}')
gen = '\n'.join(out)
enum = 'enum {\n\tCMT_OP_WRAP = 0, CMT_OP_SYNC, CMT_OP_VBB, CMT_OP_RT, CMT_OP_VBDATA, CMT_OP_IBDATA, CMT_OP_EFFECT, CMT_OP_DISPOSEEFFECT,\n' + \
       ''.join(f'\tCMT_OP_{n},\n' for n in ops) + '\tCMT_OP_COUNT\n};'
opnames = 'static const char *cmt_opnames[] = {"wrap","sync","vbbind","rendertargets","vbdata","ibdata","applyeffect","disposeeffect",' + ''.join(f'"{n}",' for n in ops) + '};'
cases = '\n'.join(f'\t\tcase CMT_OP_{n}: CMT_R_{n}(P, p); break;' for n in ops)
assigns = '\n'.join(f'\tdev->{n} = CMT_{n};' for r, n, a in fns if n not in CUSTOM)
tmpl = open(os.path.join(os.path.dirname(__file__), 'template.c')).read()
cfields = ''.join(f'\t{r} cache_{n}; int cache_{n}_ok;\n' for r, n in CACHED)
tmpl = tmpl.replace('/*@CACHEFIELDS@*/', cfields).replace('/*@ENUM@*/', enum + '\n' + opnames).replace('/*@GEN@*/', gen).replace('/*@CASES@*/', cases).replace('/*@ASSIGN@*/', assigns)
open(os.path.expanduser('~/src/FNA3D/src/FNA3D_CMThread.c'), 'w').write(tmpl)
print('functions', len(fns), 'async generic', len(ops))
