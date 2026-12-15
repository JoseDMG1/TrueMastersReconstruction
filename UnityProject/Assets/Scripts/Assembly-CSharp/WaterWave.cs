using UnityEngine;

// Keep the existing attack root (layer, damage and collision callbacks) for all three fronts.
public sealed class WaterWave : MonoBehaviour
{
    [SerializeField] private ParticleSystem[] fronts;
    private readonly BoxCollider[] boxes = new BoxCollider[3];
    private Vector3 origin;
    private bool hit;

    private void Awake()
    {
        origin = transform.position;
        boxes[0] = GetComponent<BoxCollider>();
        for (int i = 0; i < fronts.Length; i++)
        {
            var particles = fronts[i];
            if (i > 0)
            {
                boxes[i] = gameObject.AddComponent<BoxCollider>();
                boxes[i].isTrigger = true;
                boxes[i].size = boxes[0].size;
            }
            // Leave a short wake behind each moving front instead of firing
            // particles forward independently of its collision volume.
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0.5f;
            main.startLifetime = 0.85f;
            main.startSize = 5f;
            var emission = particles.emission;
            emission.rateOverTime = 14f;
            var shape = particles.shape;
            shape.enabled = false;
            particles.Play();
        }
        UpdateFronts();
    }

    private void LateUpdate()
    {
        UpdateFronts();
    }

    private void UpdateFronts()
    {
        float spread = Vector3.Dot(transform.position - origin, transform.forward) * .3f;
        for (int i = 0; i < fronts.Length; i++)
        {
            float x = i == 0 ? 0f : i == 1 ? -spread : spread;
            fronts[i].transform.localPosition = new Vector3(x, .35f, 0f);
            boxes[i].center = new Vector3(x, .45f, -.55f);
            boxes[i].enabled = !hit && fronts[i].isEmitting;
        }
    }

    // Near the caster more than one front can enter the same fighter in one physics step.
    public bool TryHit()
    {
        if (hit) return false;
        hit = true;
        foreach (var box in boxes) box.enabled = false;
        return true;
    }
}
