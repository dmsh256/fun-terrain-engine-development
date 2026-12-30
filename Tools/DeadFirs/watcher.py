"""The Watcher. Run with Blender --background --python Tools/DeadFirs/watcher.py."""
import sys
from pathlib import Path
from math import sin, cos, tau, pi
from random import Random
import bpy

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"ForestStumps"))
from taiga import Model, V, up, ray, root, moss, save_collection

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.context.preferences.filepaths.save_version = 0
rng = Random(5301)
m = Model("Watcher")
ash = V((.64,.76,.89))
# Centreline, radius and angular half-width of the open heartwood split.
profile = [
    (0,0,-.68,1.29,.24), (0,0,.25,1.12,.42), (.04,.04,.98,.85,.29),
    (.14,.07,1.75,.68,.045), (.24,.12,2.47,.61,.08),
    (.26,.17,3.32,.59,.28), (.38,.16,4.38,.56,.39),
    (.49,.12,5.21,.51,.23), (.57,.1,6.04,.46,.29),
    (.75,.06,6.94,.415,.165), (1,.02,7.86,.36,.04),
    (1.33,0,8.57,.32,0), (1.83,-.03,9.06,.28,0),
    (2.35,-.08,9.21,.228,0), (2.92,-.12,9.04,.17,0),
    (3.53,-.2,8.61,.12,0), (4.25,-.28,8.34,.08,0),
    (4.95,-.27,8.21,.054,0), (5.61,-.16,7.9,.032,0),
    (6.01,-.15,7.35,.009,0)]
centres = [V(row[:3]) for row in profile]
depth = V((0,1,0))
sides = 22
length = 0
for i,(p,(_,_,_,r,gap)) in enumerate(zip(centres,profile)):
    axis = centres[min(i+1,len(profile)-1)] - centres[max(i-1,0)]
    right = depth.cross(axis).normalized()
    front = axis.normalized().cross(right)
    seam = -pi/2+.13*sin(i*.92)
    ring = []
    for j in range(sides+1):
        a = seam+gap+(tau-2*gap)*j/sides
        d = right*cos(a)+front*sin(a)
        ring.append(p+d*r*(1+.066*sin(6*a+i*.36)+.044*cos(9*a)+.03*sin(3*a-i)))
    # Recessed split with worn lips and a deeply shadowed interior.
    section = ring + [ring[-1].lerp(p,.22),p+front*r*.48,ring[0].lerp(p,.22)]
    if i:
        end = length+(p-centres[i-1]).length*.62
        for k in range(len(section)):
            if k>=sides and gap==0 and profile[i-1][-1]==0:
                continue
            l=(k+1)%len(section)
            quad=[prev[k],prev[l],section[l],section[k]]
            if k in (sides+1,sides+2):
                m.face(quad,V((.009,.007,.008)))
            else:
                u=k*3/sides
                v=(k+1)*3/sides
                tone=ash*(.91+.11*cos(5*k)) if k<sides else ash*1.44
                m.face(quad,tone,0,[(u,length),(v,length),(v,end),(u,end)])
        length=end
    prev=section

# Fluted root buttresses with partially buried forked toes.
for k in range(10):
    a=k*tau/10+.11
    d=ray(a)
    side=ray(a+pi/2)
    reach=rng.uniform(1.65,2.73)
    elbow=d*reach*.69+up*.20+side*.14
    path=[centres[3]+d*.31+up*rng.uniform(-.37,.67),d*.73+up*1.07,
          d*1.02+up*.51+side*.13,elbow,d*reach-up*.18,d*(reach+.29)-up*.54]
    m.stem(path,[.27,.34,.29,.18,.082,.026],10,ash*.8)
    m.stem([elbow-d*.16,elbow+side*.38+d*.25,d*reach+side*.71-up*.38],[.125,.08,.014],6,ash*.7)
    if k%2:
        m.mound(elbow+up*.14,(.27,.15,.062),moss*.73,a)

# Crossed, tapering clumps stay legible from either side of the tree.
def fringe(p,d,length,width,color):
    for axis in (d,up.cross(d)):
        q=p-up*length*.39+d*.032
        tip=p-up*length+d*rng.uniform(-.09,.09)
        for verts in ([p-axis*width*.46,p+axis*width*.46,q+axis*width,q-axis*width],
                      [q-axis*width,q+axis*width,tip]):
            m.face(verts,color)
            m.face(verts[::-1],color)

def bough(origin,a,span,drop,needles=False):
    d=ray(a)
    cross=ray(a+pi/2)
    path=[origin,origin+d*span*.26+up*.12,
          origin+d*span*.53+cross*.16-up*drop*.24,
          origin+d*span*.84-up*drop*.42,
          origin+d*span+cross*.13-up*drop*.71,
          origin+d*span*1.03+cross*.15-up*drop]
    r=min(.17,span*.053)
    m.stem(path,[r,r*.84,r*.57,r*.32,r*.14,.009],7,ash*.81)
    for j in range(1,5):
        q=path[j].lerp(path[j+1],.14)
        wing=cross*(-1 if j%2 else 1)
        end=q+wing*span*.145+d*.34-up*.27
        m.stem([q,q+wing*span*.11+d*.17+up*.07,end,end+d*.06-up*.27],[r*.34,.026,.014,.004],5,ash*.67)
        if j==4: continue
        for k in range(7 if needles else 4):
            pos=path[j].lerp(path[j+1],rng.uniform(.05,.8))
            if needles:
                fringe(pos,d,rng.uniform(.32,.74),.122,V((.022,.033,.028))*rng.uniform(.8,1.45))
            elif rng.random()<.74:
                fringe(pos,d,rng.uniform(.22,1.13),rng.uniform(.022,.065),moss*rng.uniform(.36,.82))

for i,a,span,drop in [(4,3.32,1.32,.71),(5,.74,1.52,.96),(6,2.69,2.22,1.42),
                      (7,-.42,3.25,1.82),(8,3.48,2.57,1.07),(9,1.23,2.28,1.22),
                      (10,-.36,3.42,1.78),(11,2.83,2.11,1.23),(12,-2.6,1.88,.99),
                      (13,.26,2.48,1.76),(15,-1.1,1.43,1.32)]:
    bough(centres[i],a,span,drop,i in (11,12))
for i in (12,14,15,17):
    p=centres[i]
    m.stem([p,p+V((.19,.15,.34)),p+V((.45,.1,.42)),p+V((.74,.05,.21))],
           [.084,.052,.028,.006],6,ash)
    for j in range(6):
        fringe(p.lerp(centres[i+1],rng.random()),ray(.18),rng.uniform(.28,1.28),.052,moss*.58)

m.finish(0)
save_collection(root/"Tools/DeadFirs/Watcher.blend",root/"Assets/Models/Forest/Watcher.fbx")
