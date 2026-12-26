"""C1 windthrow. Run with Blender --background --factory-startup --python Tools/FallenTrees/arch.py."""
import sys
from pathlib import Path
from math import pi, tau, sin, cos
from random import Random
import bpy
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"ForestStumps"))
from taiga import Model, V, up, ray, root, bark, moss, white, save_collection

bpy.ops.wm.read_factory_settings(use_empty=True)
m = Model("C1_NaturalArch")
rng = Random(317)


def axis(x):
    return V((x, .1*sin(x), 3.88 + .145*x - .011*x*x))


def surface(x, a, offset=0):
    radius = .52 - .032*x + .027*cos(5*a+x*.4) + .018*sin(9*a-x*.7)
    return axis(x) + V((0, cos(a), sin(a)))*(radius+offset)


# Bark follows the length of the windthrow. Recess the circular end grain.
angles = [tau*i/28 for i in range(28)]
for i in range(41):
    x = -4.5 + i*.24
    ring = [surface(x+.12*sin(3*a+x)+.06*cos(7*a), a) for a in angles]
    if i:
        m.band(prev, ring, bark, 0, 2, ((x-.24)*.68,x*.68))
    if i in (0,40):
        inner = [p.lerp(axis(x),.14) for p in ring]
        m.band(ring if i else inner, inner if i else ring, bark, 0, 2, (0,.08))
        for k,a in enumerate(angles):
            j = (k+1)%len(ring)
            pair = [k,j] if i else [j,k]
            m.face([axis(x)]+[inner[l] for l in pair], white*.78,.65,
                   [(.5,.5)]+[(.5+.48*cos(angles[l]),.5+.48*sin(angles[l])) for l in pair])
    prev = ring

# A tapered blanket that rolls down both flanks, with irregular hanging lichen.
def edge(x):
    return .78 + .19*sin(3*x) + .1*cos(8*x) + sum(.65*max(0,1-abs(x-k)*2) for k in (-3,-.2,2.3))

xs = [-4.45+i*.115 for i in range(82)]
m.carpet([[surface(x,pi/2+(k/6-1)*edge(x)+.11*sin(x*2),
                    -.055 if k in (0,12) or x in (xs[0],xs[-1]) else .064+.028*sin(9*x+k))
           for x in xs] for k in range(13)])
for s in (-1,1):
    for center in (-3,-.2,2.3):
        for i in range(-3,4):
            x = center+.085*i
            p = surface(x,pi/2+s*(edge(x)*.83+.11*s*sin(2*x)),.04)
            h = rng.uniform(.48,1.1)*(1-.17*abs(i))
            m.mound(p-up*(h*.18),(.097,.078,h*.37),moss*rng.uniform(.68,1),x,6)
            tip = p-up*h
            start = len(m.colors)
            m.stem([p,p-up*h*.5,tip],[.078,.05,.005],5,moss)
            # Plain moss uses the untextured material channel.
            for j in range(start,len(m.colors)):
                m.colors[j] = (*moss*.78,1)

def limb(points, radii, sides=10):
    m.stem(list(map(V,points)),radii,sides)

for x,s in [(-2,1),(.54,-1),(2.78,1),(-3.48,-1)]:
    p = axis(x)
    limb([p,p+V((.23,s*.37,.45)),p+V((.56,s*.56,.62)),p+V((.85,s*.66,.99))],
         [.25,.15,.085,.032])

# Upturned root plate, trailing over the outcrop.
for i in range(11):
    a = i*tau/11
    d = V((0,cos(a),sin(a)))
    p = axis(-4.05)
    q = p+d*.75+V((-.65,0,0))
    r = p+d*1.24+V((-1.28,0,-.14))
    limb([p,q,r,r+V((-.56,.11,-.59)),r+V((-.87,-.2,-.77))],[.38,.26,.16,.087,.018])
    limb([q,q+d*.52+V((-.2,0,0)),q+d*.68+V((-.58,0,-.32))],[.13,.067,.015])
for s in (-1,1):
    limb([(-3.35,0,3.24),(-4,s*.86,3),(-4.76,s*1.51,2.53),(-4.93,s*1.79,1.45),(-5.6,s*1.64,.83)],
         [.31,.19,.14,.09,.02])

# Rooted snag and two diverging limbs enclosing the far end.
limb([(4.2,0,-.72),(4.45,0,.42),(4.64,.06,1.68),(4.31,0,3.14),(4.36,.58,4.48),
      (4.08,.84,5.7),(4.39,.89,7.15),(4.24,1,7.63)],[1,.79,.58,.52,.4,.33,.2,.12],20)
limb([(4.51,0,2.1),(4.3,-.1,3.34),(4.56,-.6,4.5),(5.04,-.81,5.42),(5.58,-.7,5.91)],
     [.48,.43,.32,.18,.07],15)
limb([(4.45,0,2.88),(3.93,0,3.71),(3.03,.08,3.91),(2.52,.1,3.88)],[.44,.34,.18,.064])
limb([(4.19,.86,5.43),(3.65,.97,6.14),(3.18,1.23,6.37)],[.26,.13,.04])
for i in range(9):
    a = tau*i/9
    p = V((4.43,0,0))
    d = ray(a)
    limb([p+up*rng.uniform(1.1,1.97),p+d*.65+up*.52,p+ray(a+.22)*1.21+up*.15,
          p+d*rng.uniform(1.6,2.36)-up*.39],[.38,.34,.21,.04])
    m.mound(p+d*.86+up*.43,(.43,.18,.12),moss,a)

m.finish(0)
save_collection(root/"Tools/FallenTrees/C1.blend", root/"Assets/Models/Forest/C1Arch.fbx")
