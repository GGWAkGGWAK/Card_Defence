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
        private SpriteRenderer marker;
        private TextMesh invalidMarker;
        private float cameraAspect = -1f;
        private const float BoardY = 1.2f;

        private static Vector3 Center(int x, int y) => new Vector3(x - 5f, y - 5f + BoardY, 0f);

        private void ConfigureBoard()
        {
            var texture = Texture2D.whiteTexture;
            tileSprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(.5f, .5f), texture.width);
            for (int y = 0; y < Rules.BoardSize; y++)
                for (int x = 0; x < Rules.BoardSize; x++)
                {
                    Vector3 point = Center(x, y) - new Vector3(.5f, .5f);
                    int suit = y >= 10 ? 0 : x < 2 ? 1 : y < 2 ? 2 : x >= 10 ? 3 : -1;
                    Color color = suit >= 0 ? Color.Lerp(new Color(.04f, .11f, .16f), SuitColors[suit], .20f) :
                        new Color(.07f, .19f, .22f);
                    if (!Rules.CellAllowed(x, y))
                    {
                        if (x % 2 == 0 && y % 2 == 0)
                            BoardLabel(transform, "Blocked", Center(x, y), .42f, 0).text = "×";
                        continue;
                    }
                    CreateTile(point, color, .96f, -5);
                }

            Vector3[] stripLabels = { new Vector3(0, 5.5f), new Vector3(-5.5f, 0),
                new Vector3(0, -5.5f), new Vector3(5.5f, 0) };
            for (int i = 0; i < 4; i++)
            {
                TextMesh label = BoardLabel(transform, "SuitStrip", stripLabels[i] + Vector3.up * BoardY, .45f, -3);
                label.text = Symbols[i];
                label.color = SuitColors[i] * new Color(1, 1, 1, .55f);
            }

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
            marker = CreateTile(Vector3.zero, Color.clear, 1.98f, 2);
            invalidMarker = BoardLabel(marker.transform, "InvalidPlacement", Vector3.zero, .29f, 22);
            invalidMarker.text = "×";
            marker.gameObject.SetActive(false);
            FitCamera();
            VisualAssetLibrary.CreateArenaBackground();
        }

        private SpriteRenderer CreateTile(Vector3 point, Color color, float size, int order)
        {
            var tile = new GameObject("BoardTile", typeof(SpriteRenderer));
            tile.transform.SetParent(transform, false);
            tile.transform.position = point;
            tile.transform.localScale = new Vector3(size, size, 1f);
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

        private void HandlePointer()
        {
            if (bossRewardPending) return;
            bool down = Input.GetMouseButtonDown(0), held = Input.GetMouseButton(0), up = Input.GetMouseButtonUp(0);
            bool cancelled = false;
            Vector2 point = Input.mousePosition;
            int finger = -1;
            if (Input.touchCount > 0)
            {
                Touch touch = Input.GetTouch(0);
                finger = touch.fingerId;
                point = touch.position;
                down = touch.phase == TouchPhase.Began;
                held = touch.phase == TouchPhase.Moved || touch.phase == TouchPhase.Stationary;
                up = touch.phase == TouchPhase.Ended;
                cancelled = touch.phase == TouchPhase.Canceled;
            }
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (helpPanel.activeSelf) CloseHelp();
                else if (placement || preview.HasValue) CancelPreview();
                else OpenHelp();
                return;
            }
            if (cancelled) { CancelPreview(); return; }
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(finger))
            {
                if (up) { if (dragged != null) CancelPreview(); dragged = null; }
                return;
            }
            if (helpPanel.activeSelf) return;

            Vector3 world = boardCamera.ScreenToWorldPoint(point);
            Vector3 local = world - Vector3.up * BoardY;
            int cellX = Mathf.FloorToInt(local.x + 6f), cellY = Mathf.FloorToInt(local.y + 6f);
            var anchor = new Vector2Int(Mathf.RoundToInt(local.x + 5f), Mathf.RoundToInt(local.y + 5f));
            if (down)
            {
                pointerStart = point;
                dragged = placement ? null : PieceAt(cellX, cellY);
            }
            if (held && dragged != null && (point - pointerStart).sqrMagnitude >= 256f)
            {
                selected = dragged;
                preview = anchor;
            }
            if (!up) return;
            if (dragged != null && (point - pointerStart).sqrMagnitude >= 256f)
            {
                selected = dragged;
                preview = anchor;
                if (PreviewValid()) Confirm();
                else { CancelPreview(); notice = "이동 불가 · 기존 위치 유지"; }
            }
            else if (placement) preview = anchor;
            else
            {
                Piece tapped = PieceAt(cellX, cellY);
                if (tapped != null) { selected = tapped; preview = null; }
                else if (selected != null) preview = anchor;
            }
            dragged = null;
            UpdateHud();
        }

        private Piece PieceAt(int x, int y)
        {
            if (!Rules.CellAllowed(x, y)) return null;
            int id = occupancy[x, y];
            if (id == 0) return null;
            foreach (Piece piece in pieces) if (piece.Id == id) return piece;
            return null;
        }

        private bool PreviewValid()
        {
            if (ended || !preview.HasValue) return false;
            Vector2Int point = preview.Value;
            if (placement)
                return pieces.Count < Rules.Capacity && (placingReward ? rewards.Count > 0 : gold >= Rules.SummonCost) &&
                    Rules.Fits(point.x, point.y, occupancy);
            return selected != null && selected.MoveWait <= 0f && (selected.X != point.x || selected.Y != point.y) &&
                Rules.Fits(point.x, point.y, occupancy, selected.Id);
        }

        private void BeginSummon()
        {
            if (ended || gold < Rules.SummonCost || pieces.Count >= Rules.Capacity) return;
            CancelPreview();
            selected = null;
            placement = true;
            notice = "배치할 위치를 선택하고 확정하세요";
            UpdateHud();
        }

        private void Confirm()
        {
            if (!PreviewValid()) return;
            Vector2Int position = preview.Value;
            if (placingReward)
            {
                RewardPiece reward = rewards[0];
                selected = AddPiece(position.x, position.y, reward.hand, reward.suit);
                rewards.RemoveAt(0);
                Save();
                notice = "보상 기물 배치 완료";
            }
            else if (placement)
            {
                if (!TrySummon(position.x, position.y)) return;
                notice = PokerHandInfo.KoreanName(selected.Hand) + " " + Symbols[(int)selected.Suit] + " 소환";
            }
            else if (TryMove(selected, position.x, position.y)) notice = "재배치 완료";
            CancelPreview();
            UpdateHud();
        }

        private void CancelPreview()
        {
            placement = false;
            placingReward = false;
            preview = null;
            dragged = null;
        }

        private void RefreshBoard()
        {
            bool valid = PreviewValid();
            marker.gameObject.SetActive(preview.HasValue);
            if (preview.HasValue)
            {
                marker.transform.position = Center(preview.Value.x, preview.Value.y);
                marker.color = valid ? new Color(.25f, 1f, .60f, .44f) : new Color(1f, .2f, .23f, .35f);
                invalidMarker.gameObject.SetActive(!valid);
            }
            foreach (Piece piece in pieces)
            {
                bool highlight = selected == piece;
                if (piece.Highlighted == highlight) continue;
                piece.Highlighted = highlight;
                piece.Visual.SetSelected(highlight);
            }
        }

        private void OnDestroy()
        {
            if (tileSprite != null) Destroy(tileSprite);
            if (theme != null) Destroy(theme);
        }
    }
}
