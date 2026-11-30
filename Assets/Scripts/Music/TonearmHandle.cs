using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Music
{
    /// <summary>
    /// Tête du bras de la platine : on la saisit (grip) pour lever l'aiguille et déplacer le bras,
    /// on lâche au-dessus du disque pour poser l'aiguille (ailleurs, le bras retourne sur son repose-bras).
    /// </summary>
    public class TonearmHandle : XRBaseInteractable
    {
        [SerializeField] Turntable m_Table;
        [Tooltip("Pièce allumée par la surbrillance (le bras).")]
        [SerializeField] Transform m_Model;

        public Transform model => m_Model;

        protected override void Awake()
        {
            base.Awake();
            if (m_Table == null) m_Table = GetComponentInParent<Turntable>();
        }

        Vector3 Hand => interactorsSelecting[0].GetAttachTransform(this).position;

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            m_Table.GrabArm(Hand);
            FingerTips.Pulse(args.interactorObject, 0.3f, 0.03f);
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractable(updatePhase);
            if (updatePhase == XRInteractionUpdateOrder.UpdatePhase.Dynamic && isSelected) m_Table.MoveArm(Hand);
        }

        protected override void OnSelectExited(SelectExitEventArgs args)
        {
            base.OnSelectExited(args);
            if (!isSelected) m_Table.ReleaseArm();
        }
    }
}
