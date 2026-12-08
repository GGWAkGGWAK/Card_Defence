using System.Collections.Generic;
using CardDefense.Cards;
using UnityEngine;
using UnityEngine.EventSystems;
using Rules = CardDefense.Core.ProbabilityDefenseRules;

namespace CardDefense.Core
{
    public sealed partial class ProbabilityDefenseSession
    {
        private static readonly string[] Symbols = { "♠", "♦", "♥", "♣" };
        private static readonly Color[] SuitColors = {
            new Color(.61f, .76f, 1f), new Color(1f, .79f, .32f),
            new Color(1f, .47f, .54f), new Color(.42f, 1f, .66f)
        };
        private Sprite tileSprite;
        private readonly List<Piece> selection = new List<Piece>();
        private readonly TextMesh[] suitMarkers = new TextMesh[4];
        private bool pointerDown, multiSelect, touchGesture;
        private Vector2 pointerStart, pointerCurrent;
        private int activeFinger;
        private float cameraAspect = -1f;
        private const float BoardY = 1.2f;

        private static Vector3 Center(int x, int y) => new Vector3(x - 5f, y - 5f + BoardY, 0f);

        private void ConfigureBoard()
        {
            var texture = Texture2D.whiteTexture;
            tileSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, .5f), texture.width);
            Vector3 center = new Vector3(0, BoardY);
            CreateTile(center, new Color(.07f, .19f, .22f), new Vector2(8, 8), -5, "BoardCenter");
            for (int i = 0; i < 4; i++)
            {
                var suit = (CardSuit)i;
                Vector2 anchor = StripPoint(suit, 0, 5f);
                Vector2 size = i % 2 == 0 ? new Vector2(8, 2) : new Vector2(2, 8);
                CreateTile(anchor, Color.Lerp(new Color(.04f, .11f, .16f), SuitColors[i], .24f),
                    size, -5, "SuitZone");
                TextMesh label = BoardLabel(transform, "SuitStrip" + i, StripPoint(suit, 0, 5.65f), .45f, 250);
                label.text = Symbols[i];
                label.color = SuitColors[i];
                suitMarkers[i] = label;
            }
            for (int y = -1; y <= 1; y += 2)
                for (int x = -1; x <= 1; x += 2)
                    BoardLabel(transform, "Blocked", new Vector3(x * 5, BoardY + y * 5), .42f, 0).text = "×";
            BoardLabel(transform, "SummonPoint", SummonPoint + Vector2.down * .40f, .2f, 1).text = "소환";

            Vector3[] corners = { new Vector3(-6.7f, 6.7f), new Vector3(6.7f, 6.7f),
                new Vector3(6.7f, -6.7f), new Vector3(-6.7f, -6.7f) };
            var waypoints = new Transform[corners.Length];
            var route = path.GetComponent<LineRenderer>();
            if (route != null) { route.useWorldSpace = true; route.loop = true; route.positionCount = corners.Length; }
            for (int i = 0; i < corners.Length; i++)
            {
                var point = new GameObject("ProbabilityWaypoint").transform;
                point.SetParent(path.transform, false);
                point.position = corners[i] + Vector3.up * BoardY;
                waypoints[i] = point;
                if (route != null) route.SetPosition(i, point.position);
            }
            path.Configure(waypoints);
            FitCamera();
            VisualAssetLibrary.CreateArenaBackground();
        }

        private SpriteRenderer CreateTile(Vector3 point, Color color, Vector2 size, int order, string name)
        {
            var tile = new GameObject(name, typeof(SpriteRenderer));
            tile.transform.SetParent(transform, false);
            tile.transform.position = point;
            tile.transform.localScale = new Vector3(size.x, size.y, 1f);
            var renderer = tile.GetComponent<SpriteRenderer>();
            renderer.sprite = tileSprite;
            renderer.sortingOrder = order;
            renderer.color = color;
            return renderer;
        }

        private static TextMesh BoardLabel(Transform parent, string name, Vector3 offset, float size, int order)
        {
            var label = new GameObject(name, typeof(TextMesh)).GetComponent<TextMesh>();
            label.transform.SetParent(parent, false);
            label.transform.localPosition = offset;
            label.anchor = TextAnchor.MiddleCenter;
            label.fontSize = 64;
            label.characterSize = size;
            label.GetComponent<MeshRenderer>().sortingOrder = order;
            return label;
        }

        private void FitCamera()
        {
            if (Mathf.Approximately(boardCamera.aspect, cameraAspect)) return;
            cameraAspect = boardCamera.aspect;
            boardCamera.orthographicSize = Mathf.Max(11.75f, 7.9f / Mathf.Max(.1f, cameraAspect));
            VisualAssetLibrary.FitArenaBackgroundToCamera(boardCamera);
        }

        private static Vector2 SummonPoint => new Vector2(0, BoardY - 3.5f);

        private static Vector2 StripPoint(CardSuit suit, float along, float depth)
        {
            switch (suit)
            {
                case CardSuit.Spade: return new Vector2(along, BoardY + depth);
                case CardSuit.Diamond: return new Vector2(-depth, BoardY + along);
                case CardSuit.Heart: return new Vector2(along, BoardY - depth);
                default: return new Vector2(depth, BoardY + along);
            }
        }

        private static int Region(Vector2 p)
        {
            p.y -= BoardY;
            float x = Mathf.Abs(p.x), y = Mathf.Abs(p.y);
            if (!(x <= 6f && y <= 6f) || (x >= 4f && y >= 4f)) return -2;
            if (y > 4f) return p.y > 0 ? 0 : 2;
            if (x > 4f) return p.x < 0 ? 1 : 3;
            return -1;
        }

        private static bool DestinationAllowed(Vector2 position) => Region(position) >= -1;

        private bool OrderMove(Piece piece, Vector2 goal)
        {
            if (piece == null || !DestinationAllowed(goal)) return false;
            piece.Goal = goal;
            Vector2 delta = goal - (Vector2)piece.Visual.transform.position;
            piece.Moving = delta.sqrMagnitude > .000001f;
            if (piece.Moving) PlayAttackerAnimation(piece, false, delta.x);
            return true;
        }

        private static void AdvanceMove(Piece piece, float dt)
        {
            Vector2 position = piece.Visual.transform.position;
            Vector2 goal = piece.Goal;
            int from = Region(position), to = Region(goal);
            // The center connects every strip without crossing a blocked corner.
            Vector2 waypoint = from >= 0 && to >= 0 && from != to
                ? new Vector2(0f, BoardY) : goal;
            Vector2 next = Vector2.MoveTowards(position, waypoint, 4f * dt);
            piece.Visual.transform.position = next;
            if (piece.Actor != null && Mathf.Abs(next.x - position.x) > .0001f)
                piece.Actor.flipX = next.x < position.x;
            piece.Moving = next != goal;
        }

        public void RallySuit(CardSuit suit)
        {
            if (ended || RewardPending || (uint)suit >= 4) return;
            int incoming = 0;
            var occupied = new List<float>();
            foreach (Piece piece in pieces)
            {
                if (piece.Suit != suit) continue;
                Vector2 destination = piece.Moving ? piece.Goal : (Vector2)piece.Visual.transform.position;
                if (Region(destination) == (int)suit)
                    occupied.Add((int)suit % 2 == 0 ? destination.x : destination.y - BoardY);
                else incoming++;
            }
            if (incoming == 0) return;
            occupied.Sort();
            float spacing = Mathf.Min(.95f, 7.4f / Mathf.Max(1, incoming - 1));
            int slot = 0;
            foreach (Piece piece in pieces)
            {
                if (piece.Suit != suit ||
                    Region(piece.Moving ? piece.Goal : (Vector2)piece.Visual.transform.position) == (int)suit) continue;
                float offset = occupied.Count == 0
                    ? (slot++ - (incoming - 1) * .5f) * spacing
                    : WidestStripGap(occupied);
                OrderMove(piece, StripPoint(suit, offset, 5.1f));
            }
            notice = Symbols[(int)suit] + " " + incoming + "기 이동";
        }

        private static float WidestStripGap(List<float> positions)
        {
            float left = -3.7f, best = 0, width = -1;
            for (int i = 0; i <= positions.Count; i++)
            {
                float right = i == positions.Count ? 3.7f : Mathf.Clamp(positions[i], -3.7f, 3.7f);
                if (right - left > width)
                {
                    width = right - left;
                    best = (right + left) * .5f;
                }
                left = right;
            }
            int index = positions.BinarySearch(best);
            positions.Insert(index < 0 ? ~index : index, best);
            return best;
        }

        private bool OrderSelection(Vector2 goal)
        {
            if (selection.Count == 0 || !DestinationAllowed(goal)) return false;
            Vector2 center = Vector2.zero;
            foreach (Piece piece in selection) center += (Vector2)piece.Visual.transform.position;
            center /= selection.Count;
            // Keep relative offsets and reduce their scale until the formation fits.
            float scale = 1f;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                bool fits = true;
                foreach (Piece piece in selection)
                    if (!DestinationAllowed(goal + ((Vector2)piece.Visual.transform.position - center) * scale))
                    { fits = false; break; }
                if (fits) break;
                scale = attempt == 6 ? 0f : scale * .5f;
            }
            foreach (Piece piece in selection)
                OrderMove(piece, goal + ((Vector2)piece.Visual.transform.position - center) * scale);
            return true;
        }

        private void HandlePointer()
        {
            if (RewardPending) return;
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (helpPanel.activeSelf) CloseHelp();
                else if (selected != null || multiSelect) ClearSelection();
                else OpenHelp();
                return;
            }
            if (helpPanel.activeSelf) return;
            if (Input.GetMouseButtonDown(1) && Input.touchCount == 0 && !OverUi(-1))
            {
                OrderSelection(boardCamera.ScreenToWorldPoint(Input.mousePosition));
                return;
            }

            bool touch = Input.touchCount > 0;
            Vector2 point = Input.mousePosition;
            bool down = Input.GetMouseButtonDown(0), up = Input.GetMouseButtonUp(0);
            int finger = -1;
            if (touch)
            {
                Touch contact = Input.GetTouch(0);
                finger = contact.fingerId;
                point = contact.position;
                down = contact.phase == TouchPhase.Began;
                up = contact.phase == TouchPhase.Ended;
                if (contact.phase == TouchPhase.Canceled) { pointerDown = false; return; }
            }
            if (down)
            {
                pointerDown = !OverUi(finger);
                pointerStart = point;
                touchGesture = touch;
                activeFinger = finger;
            }
            if (!pointerDown || activeFinger != finger) return;
            pointerCurrent = point;
            if (!up) return;
            pointerDown = false;
            if (OverUi(finger)) return;
            bool additive = multiSelect || Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (!touchGesture && (point - pointerStart).sqrMagnitude >= 144f)
            {
                if (!additive) ClearSelection();
                Rect area = ScreenSelectionRect(pointerStart, point);
                foreach (Piece piece in pieces)
                    if (area.Contains(boardCamera.WorldToScreenPoint(piece.Visual.transform.position)) && !piece.Highlighted)
                        Select(piece);
                return;
            }
            Vector2 world = boardCamera.ScreenToWorldPoint(point);
            for (int i = 0; i < suitMarkers.Length; i++)
                if (((Vector2)suitMarkers[i].transform.position - world).sqrMagnitude <= .35f * .35f)
                { RallySuit((CardSuit)i); return; }
            Piece tapped = PickPiece(world, selected);
            if (tapped != null)
            {
                if (!additive) ClearSelection();
                if (!tapped.Highlighted) Select(tapped);
                else
                {
                    selection.Remove(tapped);
                    SetHighlight(tapped, false);
                    selected = selection.Count == 0 ? null : selection[selection.Count - 1];
                }
            }
            else if (touchGesture && selection.Count > 0 && !OrderSelection(world))
                notice = "이동할 수 없는 위치";
        }

        private static bool OverUi(int finger) =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(finger);

        private static Rect ScreenSelectionRect(Vector2 a, Vector2 b) =>
            Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));

        private void OnGUI()
        {
            if (!pointerDown || touchGesture || (pointerCurrent - pointerStart).sqrMagnitude < 144f) return;
            Rect area = ScreenSelectionRect(pointerStart, pointerCurrent);
            area.y = Screen.height - area.yMax;
            Color previous = GUI.color;
            GUI.color = new Color(.3f, .9f, .75f, .25f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = previous;
        }

        private Piece PickPiece(Vector2 point, Piece after)
        {
            Piece first = null;
            bool foundAfter = false;
            foreach (Piece piece in pieces)
            {
                if (((Vector2)piece.Visual.transform.position - point).sqrMagnitude > .55f * .55f) continue;
                if (first == null) first = piece;
                if (foundAfter) return piece;
                if (piece == after) foundAfter = true;
            }
            return first;
        }

        private void Select(Piece piece)
        {
            selection.Add(piece);
            selected = piece;
            SetHighlight(piece, true);
        }

        private void ClearSelection()
        {
            foreach (Piece piece in selection) SetHighlight(piece, false);
            selection.Clear();
            selected = null;
            multiSelect = pointerDown = false;
        }

        private static void SetHighlight(Piece piece, bool highlight)
        {
            piece.Highlighted = highlight;
            piece.Visual.SetSelected(highlight);
        }

        private void OnDestroy()
        {
            if (tileSprite != null) Destroy(tileSprite);
            if (theme != null) Destroy(theme);
        }
    }
}
