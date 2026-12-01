using UnityEngine;

namespace Fragile.Fire
{
    /// <summary>
    /// Matériaux du feu (flammes, fumée, braises, jet du lance-flammes, poudre de l'extincteur), préparés par
    /// Fragile > Feu > Préparer le feu et rangés dans Resources : chargés en jeu, ils sont inclus dans le build.
    /// </summary>
    [CreateAssetMenu(menuName = "Fragile/Feu (matériaux)")]
    public class FireAssets : ScriptableObject
    {
        [Tooltip("Flammes : additif, texture de flamme.")]
        public Material flame;
        [Tooltip("Fumée : transparente, sombre.")]
        public Material smoke;
        [Tooltip("Braises et étincelles : additif, petit point.")]
        public Material ember;
        [Tooltip("Poudre / neige carbonique de l'extincteur : transparente, claire.")]
        public Material powder;
        [Tooltip("Suie laissée sur les surfaces non inflammables (décalque).")]
        public Material scorch;

        static FireAssets s_Instance;
        public static FireAssets Get() => s_Instance != null ? s_Instance : s_Instance = Resources.Load<FireAssets>("FireAssets");
    }
}
