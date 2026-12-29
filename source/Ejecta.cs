using SeaPower;
using UnityEngine;

namespace PWMk1;

// A low, broken debris skirt with boiling smoke and incandescent fragments.
// Geography keeps the field fixed if the camera causes a floating-origin shift.
internal sealed class Ejecta : MonoBehaviour
{
    const float M=BossWeapons.M;
    const int Smoke=84, Shards=320, Total=Smoke+Shards;
    static Material material;
    GeoPosition center;
    double born;
    ParticleSystem system;
    readonly ParticleSystem.Particle[] particles=new ParticleSystem.Particle[Total];
    struct Grain
    {
        public Vector3 direction;
        public float speed,lift,radius,delay,life,spin;
    }
    readonly Grain[] grains=new Grain[Total];

    static Material Soot()
    {
        if(material) return material;
        const int n=128;
        var tex=new Texture2D(n,n,TextureFormat.RGBA32,true);
        var data=new Color[n*n];
        for(int i=0;i<data.Length;i++)
        {
            float x=(i%n-63.5f)/64,y=(i/n-63.5f)/64;
            float cloud=Mathf.PerlinNoise(5+4*x,5+4*y);
            float grit=Mathf.PerlinNoise(14*x+cloud,14*y+cloud);
            float r=Mathf.Sqrt(x*x+y*y);
            float a=Mathf.Clamp01((.53f+cloud*.37f+.1f*grit-r)*6);
            data[i]=new Color(1,1,1,a*(.25f+.4f*cloud+.35f*grit));
        }
        tex.SetPixels(data);
        tex.wrapMode=TextureWrapMode.Clamp;
        tex.Apply(true,true);
        material=new Material(Beam.Light){mainTexture=tex};
        return material;
    }

    internal static void Spawn(Vector3 position)
    {
        var go=SvEffects.Track(new GameObject("Cordium ejecta"));
        go.transform.position=position;
        var e=go.AddComponent<Ejecta>();
        e.center=new GeoPosition(position);
        e.born=GameTime.missionElapsedTime;
        var ps=e.system=go.AddComponent<ParticleSystem>();
        ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=ps.main;
        main.maxParticles=Total;
        main.simulationSpace=ParticleSystemSimulationSpace.Local;
        var emission=ps.emission;
        emission.enabled=false;
        var renderer=go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial=Soot();
        renderer.sortMode=ParticleSystemSortMode.Distance;
        ps.Play();
        ps.Pause();
        var rng=new System.Random(go.GetInstanceID());
        float R(float lo,float hi)=>Mathf.Lerp(lo,hi,(float)rng.NextDouble());
        for(int i=0;i<Total;i++)
        {
            bool smoke=i<Smoke;
            float a=i%13*(2*Mathf.PI/13)+R(-.19f,.19f);
            e.grains[i]=new Grain {
                direction=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a)),
                speed=smoke?R(120,480):R(90,650),
                lift=smoke?R(22,170):R(55,370),
                radius=smoke?R(290,730):R(5,36),
                delay=smoke?R(0,1.2f):R(0,.65f),
                life=smoke?R(12,26):R(2,8),
                spin=R(-145,145)
            };
        }
    }

    void LateUpdate()
    {
        float age=(float)(GameTime.missionElapsedTime-born);
        if(age<0 || age>28) { Destroy(gameObject); return; }
        transform.position=center.ToUnity();
        int count=0;
        for(int i=0;i<Total;i++)
        {
            var g=grains[i];
            float t=age-g.delay;
            if(t<0 || t>=g.life) continue;
            bool smoke=i<Smoke;
            float distance=g.speed*(smoke?3*(1-Mathf.Exp(-t/3)):t/(1+.095f*t));
            float height=smoke?g.lift*Mathf.Sqrt(t):g.lift*t-17*t*t;
            if(height<0) continue;
            float fade=Mathf.Clamp01((g.life-t)/(.48f*g.life));
            float heat=smoke?Mathf.Clamp01(1-t/(i%3==0?7f:1.45f)):i%3==0?1:0;
            Color col=Color.Lerp(new Color(.046f,.026f,.018f),new Color(1,.18f+.48f*heat, .026f),heat);
            col.a=fade*(smoke?.83f:1);
            particles[count++]=new ParticleSystem.Particle {
                position=(g.direction*distance+Vector3.up*height+Vector3.right*(t*18))*M,
                startColor=col,startSize=g.radius*M*(smoke?Mathf.Min(1.9f,.18f+Mathf.Sqrt(t)*.52f):1),
                rotation=g.spin*(smoke?1+t*.06f:t),startLifetime=g.life,remainingLifetime=g.life-t
            };
        }
        system.SetParticles(particles,count);
    }
}
