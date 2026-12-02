using System.Collections.Generic;
using UnityEngine;

namespace Rogue.Gameplay
{
    /// <summary>
    /// Céu vivo, longe do campo (não distrai): planetas girando, naves de carga cruzando, frotas grandes passando
    /// bem devagar, caças em combate num círculo alto (com tiros de laser e explosões de vez em quando) e estrelas
    /// cadentes. Tudo é só visual (sem colisão) e barato: poucos objetos, movidos por código.
    /// </summary>
    public sealed class SkyTraffic : MonoBehaviour
    {
        [SerializeField] private GameObject[] fighters;
        [SerializeField] private GameObject[] cargoShips;
        [SerializeField] private Transform[] planets;
        [SerializeField] private Material trailMaterial;
        [SerializeField] private Material laserRed;
        [SerializeField] private Material laserBlue;
        [SerializeField] private GameObject explosionFx;
        [SerializeField] private Vector3 center = Vector3.zero;

        private sealed class Flyer
        {
            public Transform t;
            public Vector3 from, to;
            public float speed, travelled, length;
        }

        private sealed class Duelist
        {
            public Transform t;
            public float angle, radius, height, speed, phase, nextShot;
            public bool blue;
        }

        private readonly List<Flyer> flyers = new List<Flyer>();
        private readonly List<Duelist> duel = new List<Duelist>();
        private readonly List<(LineRenderer line, Vector3 from, Vector3 dir, float born)> bolts =
            new List<(LineRenderer, Vector3, Vector3, float)>();
        private readonly Queue<LineRenderer> boltPool = new Queue<LineRenderer>();
        private TrailRenderer[] stars;
        private float nextStar;
        private int starIndex;

        private void Start()
        {
            // Naves de carga cruzando o céu (linhas retas bem longe, em alturas diferentes).
            for (int i = 0; i < 4 && cargoShips != null && cargoShips.Length > 0; i++)
                AddFlyer(cargoShips[i % cargoShips.Length], 14f + 6f * (i % 2), Random.Range(9f, 14f), i * 0.25f);
            // Frota grande passando devagar, bem alta.
            for (int i = 0; i < 2 && cargoShips != null && cargoShips.Length > 0; i++)
                AddFlyer(cargoShips[(i + 1) % cargoShips.Length], 60f, 3.5f, 0.5f + i * 0.3f, 320f, 120f + i * 25f);

            // Combate: 3 caças de cada lado num círculo alto, um perseguindo o outro.
            for (int i = 0; i < 6 && fighters != null && fighters.Length > 0; i++)
            {
                Transform ship = Instantiate(fighters[i % fighters.Length], transform).transform;
                ship.localScale *= 3f;
                AddTrail(ship.gameObject, i % 2 == 0 ? new Color(0.5f, 0.8f, 1f) : new Color(1f, 0.5f, 0.4f), 1.2f);
                duel.Add(new Duelist
                {
                    t = ship, angle = i * 0.42f, radius = 170f + (i % 3) * 18f, height = 85f + (i % 3) * 12f,
                    speed = 0.16f + 0.01f * (i % 3), phase = i, blue = i % 2 == 0, nextShot = Time.time + Random.Range(0.5f, 2f)
                });
            }

            // Estrelas cadentes (reaproveitadas).
            stars = new TrailRenderer[4];
            for (int i = 0; i < stars.Length; i++)
            {
                var go = new GameObject("Estrela_Cadente");
                go.transform.SetParent(transform, false);
                stars[i] = AddTrail(go, new Color(1f, 0.95f, 0.85f), 2.2f);
                stars[i].time = 0.9f;
                stars[i].emitting = false;
            }
            nextStar = Time.time + 2f;
        }

        private void AddFlyer(GameObject prefab, float scale, float speed, float offset, float radius = 230f, float height = 45f)
        {
            Transform ship = Instantiate(prefab, transform).transform;
            ship.localScale *= scale;
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector3 dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            Vector3 side = Vector3.Cross(Vector3.up, dir);
            Vector3 from = center - dir * radius + side * Random.Range(-80f, 80f) + Vector3.up * (height + Random.Range(-10f, 25f));
            Vector3 to = from + dir * radius * 2f;
            var f = new Flyer { t = ship, from = from, to = to, speed = speed, length = radius * 2f };
            f.travelled = f.length * offset;
            flyers.Add(f);
        }

        private TrailRenderer AddTrail(GameObject go, Color color, float width)
        {
            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.8f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, width), new Keyframe(1f, 0f));
            trail.sharedMaterial = trailMaterial;
            trail.startColor = color;
            Color end = color; end.a = 0f;
            trail.endColor = end;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            return trail;
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            if (planets != null)
                foreach (Transform p in planets)
                    if (p != null) p.Rotate(0f, 2.5f * dt, 0f, Space.Self);

            foreach (Flyer f in flyers)
            {
                f.travelled += f.speed * dt;
                if (f.travelled > f.length) f.travelled -= f.length; // volta do começo (bem longe, ninguém vê)
                Vector3 dir = (f.to - f.from).normalized;
                f.t.position = f.from + dir * f.travelled;
                f.t.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }

            for (int i = 0; i < duel.Count; i++)
            {
                Duelist d = duel[i];
                d.angle += d.speed * dt;
                float wobble = Mathf.Sin(Time.time * 0.7f + d.phase) * 14f;
                Vector3 pos = center + new Vector3(Mathf.Cos(d.angle) * (d.radius + wobble), d.height + wobble * 0.6f,
                    Mathf.Sin(d.angle) * (d.radius + wobble));
                Vector3 vel = pos - d.t.position;
                d.t.position = pos;
                if (vel.sqrMagnitude > 0.0001f)
                    d.t.rotation = Quaternion.LookRotation(vel.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, -35f);

                // Atira no caça da frente (do outro time).
                if (Time.time >= d.nextShot)
                {
                    d.nextShot = Time.time + Random.Range(0.25f, 0.9f);
                    Duelist target = duel[(i + 1) % duel.Count];
                    Vector3 aim = (target.t.position - d.t.position).normalized;
                    FireBolt(d.t.position + aim * 4f, aim, d.blue);
                    // Explosão lá no alto só no visual: sem tremer a tela de quem está jogando.
                    if (explosionFx != null && Random.value < 0.06f)
                        AssetFx.DisableCameraShake(AssetFx.Spawn(explosionFx, target.t.position, Quaternion.identity, 6f, 2f));
                }
            }

            for (int i = bolts.Count - 1; i >= 0; i--)
            {
                var b = bolts[i];
                float age = Time.time - b.born;
                if (age > 0.7f)
                {
                    b.line.enabled = false;
                    boltPool.Enqueue(b.line);
                    bolts.RemoveAt(i);
                    continue;
                }
                Vector3 head = b.from + b.dir * age * 160f;
                b.line.SetPosition(0, head);
                b.line.SetPosition(1, head - b.dir * 9f);
            }

            if (Time.time >= nextStar && stars != null)
            {
                nextStar = Time.time + Random.Range(1.5f, 4f);
                TrailRenderer star = stars[starIndex++ % stars.Length];
                StartCoroutine(Shoot(star));
            }
        }

        private void FireBolt(Vector3 from, Vector3 dir, bool blue)
        {
            LineRenderer line = boltPool.Count > 0 ? boltPool.Dequeue() : NewBolt();
            line.sharedMaterial = blue ? laserBlue : laserRed;
            line.enabled = true;
            bolts.Add((line, from, dir, Time.time));
        }

        private LineRenderer NewBolt()
        {
            var go = new GameObject("Laser_Fundo");
            go.transform.SetParent(transform, false);
            var line = go.AddComponent<LineRenderer>();
            line.positionCount = 2;
            line.useWorldSpace = true;
            line.startWidth = 0.8f;
            line.endWidth = 0.3f;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private System.Collections.IEnumerator Shoot(TrailRenderer star)
        {
            float a = Random.Range(0f, Mathf.PI * 2f);
            Vector3 start = center + new Vector3(Mathf.Cos(a) * 260f, Random.Range(110f, 180f), Mathf.Sin(a) * 260f);
            Vector3 dir = (new Vector3(-Mathf.Cos(a), -0.35f, -Mathf.Sin(a)) + Random.insideUnitSphere * 0.4f).normalized;
            star.emitting = false;
            star.Clear();
            star.transform.position = start;
            star.emitting = true;
            float t = 0f;
            while (t < 0.9f)
            {
                t += Time.deltaTime;
                star.transform.position += dir * 260f * Time.deltaTime;
                yield return null;
            }
            star.emitting = false;
        }
    }
}
