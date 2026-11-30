using System.Collections;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Fragile.Music
{
    /// <summary>
    /// Disque vinyle qu'on prend à la main. Lâché au-dessus du plateau de la platine, il se cale sur l'axe
    /// et tourne avec lui ; on le reprend pour le changer. Chaque disque porte un morceau et sa pochette sur l'étiquette (deux faces).
    /// </summary>
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public class VinylRecord : MonoBehaviour
    {
        [SerializeField] AudioClip m_Clip;
        [Tooltip("Étiquettes (face A et face B) : la pochette du morceau y est imprimée.")]
        [SerializeField] Renderer[] m_Labels = new Renderer[0];

        enum State { Free, Stored, Seating, Seated }

        State m_State = State.Free;
        Rigidbody m_Body;
        XRGrabInteractable m_Grab;
        Turntable m_Table;
        RecordStack m_Stack;

        public AudioClip clip => m_Clip;

        void Awake()
        {
            m_Body = GetComponent<Rigidbody>();
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Grab.selectEntered.AddListener(OnGrab);
            m_Grab.selectExited.AddListener(OnRelease);
        }

        /// <param name="cover">Pochette (recadrée au centre si elle n'est pas carrée) ; sans pochette, étiquette de couleur unie.</param>
        public void Init(AudioClip clip, Turntable table, Color color, Texture2D cover)
        {
            m_Clip = clip; m_Table = table;
            var block = new MaterialPropertyBlock();
            if (cover != null)
            {
                float w = cover.width, h = cover.height;
                var st = w > h ? new Vector4(h / w, 1f, (1f - h / w) / 2f, 0f) : new Vector4(1f, w / h, 0f, (1f - w / h) / 2f);
                block.SetTexture("_BaseMap", cover);
                block.SetVector("_BaseMap_ST", st);
                block.SetColor("_BaseColor", Color.white);
            }
            else
            {
                block.SetTexture("_BaseMap", Texture2D.whiteTexture);
                block.SetColor("_BaseColor", color);
            }
            foreach (var r in m_Labels) if (r != null) r.SetPropertyBlock(block);
        }

        /// <summary>Rangé dans la pile : immobile jusqu'à ce qu'on le prenne.</summary>
        public void Store(RecordStack stack, Vector3 localPos, Quaternion localRot)
        {
            m_Stack = stack;
            m_State = State.Stored;
            m_Body.isKinematic = true;
            m_Body.interpolation = RigidbodyInterpolation.None;
            transform.SetParent(stack.transform, false);
            transform.SetLocalPositionAndRotation(localPos, localRot);
        }

        /// <summary>Libéré de la pile (un disque en dessous a été pris) : il retombe.</summary>
        public void Release()
        {
            if (m_State != State.Stored) return;
            SetFree();
        }

        void SetFree()
        {
            m_State = State.Free;
            transform.SetParent(null, true);
            m_Body.isKinematic = false;
            m_Body.interpolation = RigidbodyInterpolation.Interpolate;
            m_Body.WakeUp();
        }

        void OnGrab(SelectEnterEventArgs args)
        {
            if (m_State == State.Seated || m_State == State.Seating)
            {
                StopAllCoroutines();
                m_Table.Unseat(this);
            }
            else if (m_State == State.Stored && m_Stack != null) m_Stack.Taken(this);
            m_State = State.Free;
            transform.SetParent(null, true);
            FingerTips.Pulse(args.interactorObject, 0.25f, 0.03f);
        }

        void OnRelease(SelectExitEventArgs args)
        {
            if (m_Grab.isSelected) return;   // encore tenu par l'autre main
            // XRI remet l'état cinématique d'avant la prise (disque pris dans la pile) : il doit tomber.
            m_Body.isKinematic = false;
            m_Body.interpolation = RigidbodyInterpolation.Interpolate;
            if (isActiveAndEnabled) StartCoroutine(AfterRelease());
        }

        IEnumerator AfterRelease()
        {
            yield return null;   // laisse XRI appliquer le lancer
            if (m_Grab.isSelected || m_State != State.Free) yield break;
            if (m_Table != null && m_Table.CanSeat(transform.position)) StartCoroutine(SeatOnTable());
        }

        IEnumerator SeatOnTable()
        {
            m_State = State.Seating;
            var seat = m_Table.seat;
            m_Table.Seat(this);
            m_Body.isKinematic = true;
            m_Body.interpolation = RigidbodyInterpolation.None;
            transform.SetParent(seat, true);

            // Face visible conservée (face A ou B), orientation autour de l'axe conservée.
            bool up = Vector3.Dot(transform.up, seat.up) >= 0f;
            var world = Quaternion.FromToRotation(transform.up, up ? seat.up : -seat.up) * transform.rotation;
            var toRot = Quaternion.Inverse(seat.rotation) * world;
            var fromRot = transform.localRotation;
            var fromPos = transform.localPosition;
            for (float t = 0f; t < 1f;)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / 0.18f);
                float e = 1f - (1f - t) * (1f - t);
                transform.SetLocalPositionAndRotation(Vector3.Lerp(fromPos, Vector3.zero, e), Quaternion.Slerp(fromRot, toRot, e));
                yield return null;
            }
            m_State = State.Seated;
        }
    }
}
