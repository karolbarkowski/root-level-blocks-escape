using UnityEngine;

namespace BlocksEscape
{
    // One piece of the fence: a post and the rail arms that lead halfway to the neighbouring posts (FenceOutline).
    [DisallowMultipleComponent]
    public sealed class WallCell : MonoBehaviour
    {
        const float ArmLength = 0.5f; // of the rail model, in cells

        [SerializeField] GameObject post;
        [SerializeField] GameObject[] arms = new GameObject[4]; // clockwise from the top (+Z)

        // The rails' ends seen from the post, in level directions (x right, y down); zero for no rail.
        public Vector2 ArmA { get; private set; }
        public Vector2 ArmB { get; private set; }

        public void Connect(FenceOutline.Piece piece)
        {
            ArmA = piece.ArmA;
            ArmB = piece.ArmB;
            post.SetActive(piece.Post);
            Board.RecordPrefabInstanceChanges(post);
            Arm(0, -ArmA.y, -ArmB.y);
            Arm(1, ArmA.x, ArmB.x);
            Arm(2, ArmA.y, ArmB.y);
            Arm(3, -ArmA.x, -ArmB.x);
        }

        void Arm(int i, float a, float b)
        {
            float length = Mathf.Max(a, b);
            arms[i].SetActive(length > 0.001f);
            if (length > 0.001f) arms[i].transform.localScale = new Vector3(1f, 1f, length / ArmLength);
            Board.RecordPrefabInstanceChanges(arms[i]);
            Board.RecordPrefabInstanceChanges(arms[i].transform);
        }
    }
}
