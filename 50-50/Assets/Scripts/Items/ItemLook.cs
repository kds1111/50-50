using UnityEngine;

namespace FiftyFifty.Items
{
    /// <summary>
    /// Shared visuals for the power-ups: glowing shapes drawn with the portal swirl material,
    /// and short spark bursts. Everything is built in code, so no prefabs need wiring.
    /// </summary>
    public static class ItemLook
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");
        private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
        private static readonly int FlareId = Shader.PropertyToID("_Flare");
        private static readonly int SpeedId = Shader.PropertyToID("_Speed");

        /// <summary>
        /// A glowing primitive with no collider, coloured through a property block. Returns its
        /// renderer, or null with no material (the item still works, it just isn't drawn).
        /// </summary>
        public static MeshRenderer Glow(string name, PrimitiveType shape, Transform parent, Material material, Color colour, float glow = 2f, float opacity = 0.9f)
        {
            if (material == null)
            {
                return null;
            }

            GameObject go = GameObject.CreatePrimitive(shape);
            go.name = name;

            // Immediately, not at the end of the frame: a solid collider left for even one step
            // would knock a board that happens to be standing where it appears.
            Object.DestroyImmediate(go.GetComponent<Collider>());

            if (parent != null)
            {
                go.transform.SetParent(parent, false);
            }

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            Tint(renderer, colour, glow, opacity, 0f);
            return renderer;
        }

        /// <summary>Recolour a Glow shape. Flare 0 to 1 brightens it and speeds the swirl.</summary>
        public static void Tint(MeshRenderer renderer, Color colour, float glow, float opacity, float flare)
        {
            if (renderer == null)
            {
                return;
            }

            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, colour);
            block.SetFloat(GlowId, glow);
            block.SetFloat(AspectId, 1f);
            block.SetFloat(OpacityId, opacity);
            block.SetFloat(FlareId, flare);
            block.SetFloat(SpeedId, 3f);
            renderer.SetPropertyBlock(block);
        }

        /// <summary>A one-off burst of sparks in one colour, cleaned up when it has faded.</summary>
        public static void Burst(Vector3 position, Color colour, int count, float speed, Material material)
        {
            if (material == null || count <= 0)
            {
                return;
            }

            var go = new GameObject("Item Sparks");
            go.transform.position = position;

            var sparks = go.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = sparks.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.2f);
            main.startColor = colour;
            main.gravityModifier = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = count;

            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.2f;

            ParticleSystem.SizeOverLifetimeModule size = sparks.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            sparks.Play();
            sparks.Emit(count);
            Object.Destroy(go, 2f);
        }
    }
}
