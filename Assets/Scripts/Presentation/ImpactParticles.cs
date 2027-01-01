using UnityEngine;
using UnityEngine.Rendering;

namespace Strategy.Presentation
{
    // Спільні системи працюють у світових координатах. Дим залишається після повернення снаряда в пул.
    internal sealed class ImpactParticles
    {
        private readonly ParticleSystem _flash, _fire, _smoke, _debris, _sparks;
        private readonly System.Random _random = new();

        public ImpactParticles(Transform parent, CombatFxProfile profile)
        {
            _flash = Layer(parent, "Impact Flash", profile.flash, 128, .82f, 1.45f);
            _fire = Layer(parent, "Fire", profile.fire, 384, .6f, 1.6f);
            _smoke = Layer(parent, "Smoke and dust", profile.smoke, 1536, .55f, 1.95f);
            _debris = Layer(parent, "Debris", profile.smoke, 512, 1, .5f, 1.25f);
            _sparks = Layer(parent, "Sparks", profile.streak, 1024, 1, .22f, .85f);
            var sparks = _sparks.GetComponent<ParticleSystemRenderer>();
            sparks.renderMode = ParticleSystemRenderMode.Stretch;
            sparks.lengthScale = 2.25f;
            sparks.velocityScale = .029f;
        }

        private static ParticleSystem Layer(Transform parent, string name, Material material, int budget,
            float startScale, float endScale, float gravity = 0)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = budget;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, startScale, 1, endScale));
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, .1f),
                new GradientColorKey(new Color(.55f, .4f, .28f), 1) },
                new[] { new GradientAlphaKey(1, .1f), new GradientAlphaKey(.55f, .48f), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            // Screen-relative minimum makes brief effects legible at RTS maximum zoom.
            renderer.minParticleSize = .0025f;
            return particles;
        }

        public void SmallMuzzle(Vector3 point, Vector3 forward, float scale)
        {
            Emit(_flash, point, forward * scale * 2, 1.58f * scale, .082f, Color.white);
            Emit(_fire, point + forward * (.25f * scale), forward * (5 * scale), .98f * scale, .07f, Color.white);
            Emit(_smoke, point, (forward + Vector3.up) * scale, 1.2f * scale, .38f, new Color(.57f, .54f, .49f, .43f));
        }

        public void Ricochet(Vector3 point, Vector3 direction)
        {
            Emit(_flash, point, Vector3.zero, .3f, .05f, Color.white);
            Sparks(point, direction, .45f, true);
        }

        public void SmallImpact(Vector3 point, Vector3 normal, ShotStyle style)
        {
            float scale = style.impactScale;
            var center = point + normal * (.12f * scale);
            Emit(_flash, center, Vector3.zero, scale * 3.2f, .096f, Color.white);
            if (style.flames > 0)
                Emit(_fire, center, Vector3.up * scale, 2.1f * scale, .23f, Color.white);
            Emit(_smoke, center, Vector3.up * Mathf.Sqrt(scale), 1.7f * scale,
                style.smokeDuration, new Color(.24f, .21f, .19f, .75f));
            for (int i = 0; i < 4; i++)
            {
                var direction = normal + Radial() + Vector3.up * Range(.3f, 1.4f);
                Emit(_sparks, center, direction * (5.5f * scale), scale * .13f, Range(.17f, .36f),
                    new Color(1, .72f, .28f, 1));
            }
        }

        public void Muzzle(Vector3 point, Vector3 forward, float scale, bool fallback)
        {
            Emit(_flash, point, forward * scale * 2, .85f * scale, .067f, Color.white);
            for (int i = 0; i < 4; i++)
                Emit(_fire, point + forward * (.12f * i * scale), forward * (scale * (4 + i)),
                    (.78f - .12f * i) * scale, Range(.05f, .097f), new Color(1, .89f, .56f, .88f));
            if (scale > .6f)
            {
                for (int i = 0; i < 8; i++)
                {
                    var velocity = forward * Range(.52f, 2.2f) + .74f * Vector3.up + Radial() * .51f;
                    Emit(_smoke, point + forward * (i * .11f * scale), velocity * scale,
                        scale * Range(.6f, 1.08f), Range(.55f, .97f), new Color(.5f, .5f, .49f, .34f));
                }
            }
            if (fallback) Sparks(point, forward, scale, true);
        }

        public void Impact(Vector3 point, Vector3 normal, ShotStyle style, bool fallback)
        {
            float scale = style.impactScale;
            var center = point + normal * (.12f * scale);
            Emit(_flash, center, Vector3.zero, scale * 2.7f, .095f, Color.white);
            if (fallback) Sparks(center, normal, scale, false);
            for (int i = 0; i < style.flames; i++)
            {
                var dir = Radial() * Range(.25f, 1) + Vector3.up * Range(.25f, 1.5f);
                Emit(_fire, center + dir * (.18f * scale), dir * (1.85f * scale),
                    scale * Range(.92f, 1.72f), Range(.17f, .39f), new Color(1, Range(.48f, .94f), .74f, .94f));
            }
            for (int i = 0; i < style.smoke; i++)
            {
                var dir = Radial();
                bool dust = style.flames > 0 && i % 3 == 0;
                var velocity = dust ? dir * Range(1.2f, 2.4f) + Vector3.up * .13f
                    : dir * Range(.1f, .72f) + Vector3.up * Range(.65f, 1.65f);
                var tint = dust ? new Color(.45f, .37f, .27f, .46f) : new Color(.19f, .18f, .17f, .68f);
                Emit(_smoke, center + dir * (.36f * scale), velocity * Mathf.Sqrt(scale),
                    Range(.87f, 1.65f) * scale, style.smokeDuration * Range(.6f, 1) * (dust ? .5f : 1), tint);
            }
            for (int i = 0; i < style.flames * 2; i++)
            {
                var dir = Radial() * Range(1, 4) + Vector3.up * Range(2, 6);
                Emit(_debris, center, dir * Mathf.Sqrt(scale), scale * Range(.055f, .16f),
                    Range(.35f, .82f), new Color(.14f, .11f, .08f, 1));
            }
        }

        private void Sparks(Vector3 point, Vector3 direction, float scale, bool jet)
        {
            for (int i = 0; i < (jet ? 6 : 14); i++)
            {
                var dir = jet ? direction * 4 + Radial() : direction + Vector3.up * Range(.1f, 1.7f) + Radial();
                Emit(_sparks, point, dir.normalized * (scale * Range(3, 9)), scale * Range(.035f, .076f),
                    jet ? .12f : Range(.13f, .4f), new Color(1, .69f, .22f, 1));
            }
        }

        private void Emit(ParticleSystem system, Vector3 position, Vector3 velocity, float size, float time, Color tint)
        {
            system.Emit(new ParticleSystem.EmitParams
            {
                position = position, velocity = velocity, startSize = size, startLifetime = time,
                startColor = tint, rotation = Range(0, 360)
            }, 1);
        }

        private Vector3 Radial()
        {
            float angle = Range(0, 2 * Mathf.PI);
            return new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
        }

        // Візуальна випадковість не змінює послідовність бойових кидків на влучність і шкоду.
        private float Range(float min, float max) => Mathf.Lerp(min, max, (float)_random.NextDouble());
    }
}
