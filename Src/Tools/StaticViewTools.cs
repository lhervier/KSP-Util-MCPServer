using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace com.github.lhervier.ksp.util.mcpserver
{
    /// <summary>
    /// The tool that finds a static on screen: a building of the space centre, or any object the game or a mod places
    /// on a body through a PQSCity or a PQSCity2, so that a protocol can click it as the player does.
    /// </summary>
    internal static class StaticViewTools
    {
        /// <summary>How many rays a side of the grid cast over a static's rectangle on screen.</summary>
        private const int GridSide = 24;

        /// <summary>How many statics a failed search names, the nearest to the active vessel first.</summary>
        private const int NamedWhenNotFound = 15;

        /// <summary>The layer Unity's mouse events never see (Physics.IgnoreRaycastLayer).</summary>
        private const int IgnoreRaycastLayer = 2;

        public static IEnumerable<Tool> All()
        {
            yield return new Tool("locate_static",
                "Finds a static on screen in flight (a PQSCity or PQSCity2: the space centre, a launch site, a " +
                "static placed by a mod), or one of its objects: the rectangle of its colliders, a point where the " +
                "mouse would be over it as the game's mouse events see it (as mouse_click takes it), how much of " +
                "it shows, and its distance from the active vessel.",
                Schema.Object(
                    Schema.P("static", "string",
                        "the static's name, the name of its object in the game (KSC; a group of Kerbal Konstructs is " +
                        "named after the group)", true),
                    Schema.P("object", "string",
                        "the name of one of its objects to locate instead of the whole static (default: the whole " +
                        "static)")),
                LocateStatic) { Concurrent = true };
        }

        private static IEnumerator LocateStatic(ToolCall call)
        {
            if (!Require.Flight(call))
            {
                yield break;
            }
            string name = call.String("static");
            PQSSurfaceObject found = null;
            List<PQSSurfaceObject> all = new List<PQSSurfaceObject>(UnityEngine.Object.FindObjectsOfType<PQSSurfaceObject>());
            foreach (PQSSurfaceObject s in all)
            {
                if (s != null && (s.gameObject.name == name || s.SurfaceObjectName == name))
                {
                    found = s;
                    break;
                }
            }
            if (found == null)
            {
                call.Fail("No static named " + name + " is loaded; the nearest: " + string.Join(", ", Nearest(all)));
                yield break;
            }
            Transform target = found.transform;
            if (call.Has("object"))
            {
                string objectName = call.String("object");
                target = Find(found.transform, objectName);
                if (target == null)
                {
                    call.Fail("The static " + name + " holds no object named " + objectName);
                    yield break;
                }
            }
            call.Text(Describe(found, target, Look(target)));
        }

        /// <summary>The names of the statics loaded, the nearest to the active vessel first.</summary>
        private static List<string> Nearest(List<PQSSurfaceObject> all)
        {
            Vector3d vessel = FlightGlobals.ActiveVessel.GetWorldPos3D();
            all.RemoveAll(s => s == null);
            all.Sort((a, b) => ((Vector3d)a.transform.position - vessel).sqrMagnitude
                .CompareTo(((Vector3d)b.transform.position - vessel).sqrMagnitude));
            List<string> names = new List<string>();
            for (int i = 0; i < all.Count && i < NamedWhenNotFound; i++)
            {
                names.Add(all[i].gameObject.name);
            }
            return names;
        }

        /// <summary>The first object named so under a transform, the transform itself included, depth first.</summary>
        private static Transform Find(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }
            for (int i = 0; i < root.childCount; i++)
            {
                Transform t = Find(root.GetChild(i), name);
                if (t != null)
                {
                    return t;
                }
            }
            return null;
        }

        /// <summary>The colliders of an object and its children that the game can hit: enabled, on an active object.</summary>
        private static List<Collider> Colliders(Transform target)
        {
            List<Collider> colliders = new List<Collider>();
            foreach (Collider c in target.GetComponentsInChildren<Collider>(false))
            {
                if (c.enabled)
                {
                    colliders.Add(c);
                }
            }
            return colliders;
        }

        private sealed class Sight
        {
            public bool InFront;
            public Rect Rect;
            public int Samples;
            public int OnStatic;
            public int Visible;
            public int Clear;
            public Vector2? Point;
            public List<string> Interface = new List<string>();
            public string HitObject;
        }

        /// <summary>
        /// The collider Unity's mouse events (OnMouseDown and the others) would hit at a screen point (from the bottom
        /// left corner): what SendMouseEvents does, each camera that takes events tried in the order of their depth,
        /// the hit of the last one to hit anything winning. Null when none hits.
        /// </summary>
        private static Collider MouseHit(Vector2 point)
        {
            Camera[] cameras = Camera.allCameras;
            Array.Sort(cameras, (a, b) => a.depth.CompareTo(b.depth));
            Collider result = null;
            foreach (Camera camera in cameras)
            {
                if (camera.eventMask == 0 || camera.targetTexture != null || !camera.pixelRect.Contains(point))
                {
                    continue;
                }
                int mask = camera.cullingMask & camera.eventMask & ~(1 << IgnoreRaycastLayer);
                Ray ray = camera.ScreenPointToRay(point);
                float distance = camera.farClipPlane - camera.nearClipPlane;
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit, distance, mask))
                {
                    result = hit.collider;
                }
            }
            return result;
        }

        /// <summary>
        /// Casts a grid of rays from the camera over the rectangle a static covers on screen, and finds a point where
        /// the game's mouse events would hit it, away from the interface when it can.
        /// </summary>
        private static Sight Look(Transform target)
        {
            Sight sight = new Sight();
            Camera camera = CameraManager.GetCurrentCamera();
            List<Collider> colliders = Colliders(target);
            if (camera == null || !camera.enabled || colliders.Count == 0)
            {
                return sight;
            }
            // The rectangle of the eight corners of the bounds of each collider wholly in front of the camera: a static
            // can be large, the camera within it (the space centre), and a corner behind the camera makes the
            // projection of its collider meaningless.
            float xMin = float.MaxValue, yMin = float.MaxValue, xMax = float.MinValue, yMax = float.MinValue;
            foreach (Collider c in colliders)
            {
                Bounds b = c.bounds;
                Vector2 low = new Vector2(float.MaxValue, float.MaxValue), high = new Vector2(float.MinValue, float.MinValue);
                bool front = true;
                for (int i = 0; i < 8 && front; i++)
                {
                    Vector3 corner = new Vector3(
                        (i & 1) == 0 ? b.min.x : b.max.x,
                        (i & 2) == 0 ? b.min.y : b.max.y,
                        (i & 4) == 0 ? b.min.z : b.max.z);
                    Vector3 s = camera.WorldToScreenPoint(corner);
                    front = s.z > 0f;
                    low = Vector2.Min(low, s);
                    high = Vector2.Max(high, s);
                }
                if (!front)
                {
                    continue;
                }
                sight.InFront = true;
                xMin = Mathf.Min(xMin, low.x);
                yMin = Mathf.Min(yMin, low.y);
                xMax = Mathf.Max(xMax, high.x);
                yMax = Mathf.Max(yMax, high.y);
            }
            if (!sight.InFront)
            {
                return sight;
            }
            sight.Rect = Rect.MinMaxRect(xMin, yMin, xMax, yMax);
            Rect screen = Rect.MinMaxRect(Mathf.Max(xMin, 0f), Mathf.Max(yMin, 0f),
                Mathf.Min(xMax, Screen.width - 1), Mathf.Min(yMax, Screen.height - 1));
            if (screen.width <= 0f || screen.height <= 0f)
            {
                return sight;
            }
            HashSet<Collider> mine = new HashSet<Collider>(colliders);
            List<Vector2> visible = new List<Vector2>();
            for (int i = 0; i < GridSide; i++)
            {
                for (int j = 0; j < GridSide; j++)
                {
                    Vector2 point = new Vector2(
                        screen.xMin + (i + 0.5f) * screen.width / GridSide,
                        screen.yMin + (j + 0.5f) * screen.height / GridSide);
                    sight.Samples++;
                    Ray ray = camera.ScreenPointToRay(point);
                    bool onStatic = false;
                    foreach (Collider c in colliders)
                    {
                        RaycastHit hit;
                        if (c.Raycast(ray, out hit, float.MaxValue))
                        {
                            onStatic = true;
                            break;
                        }
                    }
                    if (!onStatic)
                    {
                        continue;
                    }
                    sight.OnStatic++;
                    Collider first = MouseHit(point);
                    if (first != null && mine.Contains(first))
                    {
                        sight.Visible++;
                        visible.Add(point);
                        if (PartViewTools.InterfaceAt(point).Count == 0)
                        {
                            sight.Clear++;
                        }
                    }
                }
            }
            if (visible.Count == 0)
            {
                return sight;
            }
            // The visible point nearest the middle of the visible ones, the first one free of the interface.
            Vector2 middle = Vector2.zero;
            foreach (Vector2 p in visible)
            {
                middle += p;
            }
            middle /= visible.Count;
            visible.Sort((a, b) => (a - middle).sqrMagnitude.CompareTo((b - middle).sqrMagnitude));
            Vector2 chosen = visible[0];
            bool clear = false;
            foreach (Vector2 p in visible)
            {
                if (PartViewTools.InterfaceAt(p).Count == 0)
                {
                    chosen = p;
                    clear = true;
                    break;
                }
            }
            sight.Point = chosen;
            if (!clear)
            {
                sight.Interface = PartViewTools.InterfaceAt(chosen);
            }
            Collider at = MouseHit(chosen);
            sight.HitObject = at != null ? at.gameObject.name : null;
            return sight;
        }

        /// <summary>The answer of locate_static.</summary>
        private static Dictionary<string, object> Describe(PQSSurfaceObject found, Transform target, Sight sight)
        {
            List<Collider> colliders = Colliders(target);
            int triggers = 0;
            foreach (Collider c in colliders)
            {
                if (c.isTrigger)
                {
                    triggers++;
                }
            }
            Vector3d vessel = FlightGlobals.ActiveVessel.GetWorldPos3D();
            Dictionary<string, object> answer = new Dictionary<string, object>
            {
                { "static", found.gameObject.name },
                { "type", found.GetType().Name },
                { "body", found.sphere != null ? found.sphere.name : null },
                { "object", target.name },
                { "distance", ((Vector3d)target.position - vessel).magnitude },
                { "colliders", colliders.Count },
                { "triggers", triggers },
                { "inFront", sight.InFront }
            };
            if (sight.InFront)
            {
                // Screen points count y up from the bottom edge; the answer counts it down from the top one.
                answer["rect"] = new Dictionary<string, object>
                {
                    { "x", (double)sight.Rect.xMin },
                    { "y", (double)(Screen.height - sight.Rect.yMax) },
                    { "width", (double)sight.Rect.width },
                    { "height", (double)sight.Rect.height }
                };
            }
            answer["rays"] = sight.Samples;
            answer["raysOnStatic"] = sight.OnStatic;
            answer["raysShowingStatic"] = sight.Visible;
            answer["raysShowingStaticClearOfInterface"] = sight.Clear;
            answer["shown"] = sight.OnStatic > 0 ? (double)sight.Visible / sight.OnStatic : 0.0;
            answer["point"] = sight.Point.HasValue
                ? new Dictionary<string, object>
                {
                    { "x", Math.Round((double)sight.Point.Value.x) },
                    { "y", Math.Round((double)(Screen.height - sight.Point.Value.y)) }
                }
                : null;
            answer["objectHitAtPoint"] = sight.HitObject;
            answer["interfaceOverPoint"] = sight.Interface;
            FlightCamera camera = FlightCamera.fetch;
            if (camera != null)
            {
                answer["camera"] = new Dictionary<string, object>
                {
                    { "heading", camera.camHdg * 180.0 / Math.PI },
                    { "pitch", camera.camPitch * 180.0 / Math.PI },
                    { "distance", (double)camera.Distance }
                };
            }
            return answer;
        }
    }
}
