using System;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using BetterTcgShop.Core;
using CC;
using UnityEngine;
using UnityEngine.Rendering;

namespace BetterTcgShop
{
    /// <summary>
    /// Arbeitskleidung des Lager Chefs: dunkles Polohemd, Sicherheitsweste und ein Klemmbrett in der linken Hand.
    /// Laeuft nach der Animation, weil der linke Arm fuer das Klemmbrett eine eigene Haltung braucht.
    /// </summary>
    [DefaultExecutionOrder(1000)]
    internal sealed class Outfit : MonoBehaviour
    {
        private const string Uniform = "LagerChef";
        private const float Wider = 0.014f, ArmTime = 0.35f;
        private static readonly string[] Tops = { "Polo_Shirt_01", "TShirt_01", "Shirt_01" }, Trousers = { "Cargo_Pants", "Jeans_01" }, Shoes = { "Boots_01", "Sneaker_01" };
        private static readonly string[] AllTops = { "Casual_Shirt_01", "Jacket_01", "Hoodie_01", "Shirt_01", "TShirt_01", "Polo_Shirt_01", "Suit_Jacket_01" };
        private static readonly Color Navy = new Color(0.12f, 0.17f, 0.32f), Coal = new Color(0.25f, 0.26f, 0.29f);
        private static Material _material;

        private CharacterCustomization _looks;
        private scrObj_Presets _usual, _own;
        private string _usualName;
        private Animator _anim;
        private Action<string> _info;
        private Transform _shoulder, _elbow, _hand;
        /// <summary>Drehung von "Finger nach vorne, Handflaeche nach oben" zur Hand; null, wenn sich die Finger nicht finden lassen.</summary>
        private Quaternion? _palm;
        private MeshRenderer _vest;
        private SkinnedMeshRenderer _shirt;
        private Mesh _cloth, _baked;
        private VestTie _tie;
        private readonly List<Vector3> _from = new List<Vector3>();
        private V3[] _points, _normals, _vestPoints, _vestNormals;
        private Vector3[] _to;
        private GameObject _board;
        private float _raised;
        private bool _on, _broken;

        /// <summary>Zieht die Figur an. Klappt etwas nicht, sieht er aus wie bisher.</summary>
        public static Outfit Dress(Worker body, string usualName, bool on, Action<string> info)
        {
            var o = body.gameObject.AddComponent<Outfit>();
            o._looks = body.m_CharacterCustom;
            o._usual = o._looks.Presets;
            o._usualName = usualName;
            o._anim = body.m_Anim;
            o._info = info;
            try
            {
                o._own = OwnPreset(o._looks, usualName);
                o.PutOn(true);
                o.Build(body);
                if (!on) o.PutOn(false);
            }
            catch (Exception e)
            {
                info("Arbeitskleidung klappt nicht, er kommt wie bisher: " + e);
                o._broken = true;
                o.Drop();
                o.PutOn(false);
            }
            return o;
        }

        public void Wear(bool on)
        {
            if (on == _on || _broken) return;
            try { PutOn(on); }
            catch (Exception e) { _broken = true; _info("Umziehen klappt nicht: " + e); Drop(); }
        }

        /// <summary>Zweimal Initialize ist der Weg, auf dem auch das Spiel seine Figuren umzieht.</summary>
        private void PutOn(bool on)
        {
            _on = on;
            _looks.Presets = on ? _own : _usual;
            _looks.CharacterName = on ? Uniform : _usualName;
            _looks.Initialize();
            if (on)
            {
                Tint(Tops, Navy);
                Tint(Trousers, Coal);
            }
            // Beim Umziehen baut das Spiel ein neues Oberteil.
            _shirt = on ? FindShirt() : null;
            if (_vest) _vest.enabled = on;
            if (on && _vest) OneLevel(true);
            if (!on && _board) _board.SetActive(false);
        }

        // ---------- Kleidung aus dem Spiel ----------

        /// <summary>Gesicht und Haare eines freien Aussehens, dazu Arbeitskleidung. Die Vorlagen des Spiels bleiben unveraendert.</summary>
        private static scrObj_Presets OwnPreset(CharacterCustomization looks, string name)
        {
            var from = looks.Presets.Presets.Find(p => p.CharacterName == name) ?? looks.Presets.Presets[0];
            var mine = new CC_CharacterData
            {
                CharacterName = Uniform, CharacterPrefab = from.CharacterPrefab,
                Blendshapes = from.Blendshapes.ToList(), HairNames = from.HairNames.ToList(), HairColor = from.HairColor.ToList(),
                ApparelNames = from.ApparelNames.ToList(), ApparelMaterials = from.ApparelMaterials.ToList(),
                FloatProperties = from.FloatProperties.ToList(), TextureProperties = from.TextureProperties.ToList(), ColorProperties = from.ColorProperties.ToList(),
            };
            while (mine.ApparelNames.Count < looks.ApparelTables.Count) mine.ApparelNames.Add("");
            while (mine.ApparelMaterials.Count < looks.ApparelTables.Count) mine.ApparelMaterials.Add(0);
            int top = Change(looks, mine, Tops);
            Change(looks, mine, Trousers);
            Change(looks, mine, Shoes);
            // Eine Jacke ueber dem Polohemd wuerde aus der Weste herausschauen.
            for (int i = 0; top >= 0 && i < looks.ApparelTables.Count; i++)
                if (i != top && AllTops.Contains(mine.ApparelNames[i])) mine.ApparelNames[i] = looks.ApparelTables[i].Items.Where(x => !x.Mesh).Select(x => x.Name).FirstOrDefault() ?? "";
            var presets = ScriptableObject.CreateInstance<scrObj_Presets>();
            presets.Presets = new List<CC_CharacterData> { mine };
            return presets;
        }

        private static int Change(CharacterCustomization looks, CC_CharacterData data, string[] wanted)
        {
            foreach (var name in wanted)
                for (int slot = 0; slot < looks.ApparelTables.Count; slot++)
                    if (looks.ApparelTables[slot].Items.Any(i => i.Name == name && i.Mesh))
                    {
                        data.ApparelNames[slot] = name;
                        data.ApparelMaterials[slot] = 0;
                        return slot;
                    }
            return -1;
        }

        /// <summary>Das zuletzt angezogene Stueck; das vorige verschwindet erst am Ende des Bildes.</summary>
        private Transform Worn(string[] names)
        {
            var worn = _looks.StoredCharacterData.ApparelNames;
            for (int slot = 0; slot < _looks.ApparelTables.Count && slot < worn.Count; slot++)
            {
                if (!names.Contains(worn[slot])) continue;
                var item = _looks.ApparelTables[slot].Items.First(i => i.Name == worn[slot]);
                if (!item.Mesh) continue;
                for (int i = _looks.transform.childCount - 1; i >= 0; i--)
                    if (_looks.transform.GetChild(i).name == item.Mesh.name + "(Clone)") return _looks.transform.GetChild(i);
            }
            return null;
        }

        /// <summary>renderer.materials liefert eigene Kopien, die Kleidung der anderen Figuren behaelt also ihre Farbe.</summary>
        private void Tint(string[] names, Color color)
        {
            var piece = Worn(names);
            if (!piece) return;
            foreach (var r in piece.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach (var m in r.materials)
                {
                    var tints = new[] { "_Tint", "_Tint_R", "_Tint_G", "_Tint_B" }.Where(m.HasProperty).ToList();
                    if (tints.Count == 0) tints = new[] { "_BaseColor", "_Color" }.Where(m.HasProperty).ToList();
                    foreach (var t in tints) m.SetColor(t, color);
                }
        }

        // ---------- Weste und Klemmbrett ----------

        private void Build(Worker body)
        {
            var root = _looks.CharacterRootBone ? _looks.CharacterRootBone : _looks.MainMesh ? _looks.MainMesh.rootBone : body.transform;
            var bones = root.GetComponentsInChildren<Transform>(true);
            Transform Bone(HumanBodyBones human, params string[] names)
            {
                var t = _anim.isHuman ? _anim.GetBoneTransform(human) : null;
                return t ? t : names.Select(n => bones.FirstOrDefault(b => string.Equals(b.name, n, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(b => b);
            }
            _shoulder = Bone(HumanBodyBones.LeftUpperArm, "upperarm_l");
            _elbow = Bone(HumanBodyBones.LeftLowerArm, "lowerarm_l");
            _hand = Bone(HumanBodyBones.LeftHand, "hand_l");
            var right = Bone(HumanBodyBones.RightUpperArm, "upperarm_r");
            var hips = Bone(HumanBodyBones.Hips, "pelvis");
            if (!_shoulder || !right || !hips) throw new InvalidOperationException("Knochen nicht gefunden: " + string.Join(", ", bones.Select(b => b.name).Take(80)));

            // Alles in Metern um die Koerpermitte, Blick nach vorne.
            var frame = Matrix4x4.TRS(new Vector3(hips.position.x, body.transform.position.y, hips.position.z), body.transform.rotation, Vector3.one);
            var toFrame = frame.inverse;
            Vector3 l = toFrame.MultiplyPoint3x4(_shoulder.position), r = toFrame.MultiplyPoint3x4(right.position);
            float shoulderY = (l.y + r.y) / 2, shoulderX = Mathf.Abs(r.x - l.x) / 2, bottom = toFrame.MultiplyPoint3x4(hips.position).y - 0.03f;
            if (shoulderX < 0.08f || shoulderX > 0.35f || shoulderY - bottom < 0.25f || shoulderY - bottom > 0.9f) throw new InvalidOperationException("Unerwartete Haltung: Schulter " + shoulderX + "/" + shoulderY + ", Huefte " + bottom);

            if (!_shirt) throw new InvalidOperationException("Oberteil nicht gefunden");
            var go = new GameObject("BetterTcgShopWeste") { layer = _shirt.gameObject.layer };
            go.transform.SetParent(transform, false);
            _baked = new Mesh();
            _baked.MarkDynamic();
            if (!Bake(toFrame)) throw new InvalidOperationException("Oberteil laesst sich nicht auslesen");
            var vest = Vest.Cut(_points, _normals, _baked.triangles, shoulderY, shoulderX, bottom, Wider, out _tie);
            if (vest.Triangles.Count < 300) throw new InvalidOperationException("Weste ist leer");
            _vestPoints = new V3[vest.Points.Count];
            _vestNormals = new V3[vest.Points.Count];
            _to = new Vector3[vest.Points.Count];
            _cloth = ToMesh(vest);
            _cloth.MarkDynamic();
            // Gross genug fuer jede Haltung, damit die Grenzen nicht jedes Bild neu berechnet werden muessen.
            _cloth.bounds = new Bounds(new Vector3(0, 1.2f, 0), Vector3.one * 2.4f);
            go.AddComponent<MeshFilter>().sharedMesh = _cloth;
            _vest = go.AddComponent<MeshRenderer>();
            _vest.sharedMaterial = Fabric();
            _vest.shadowCastingMode = ShadowCastingMode.Off;
            string parts = OneLevel(true);

            _board = new GameObject("BetterTcgShopKlemmbrett") { layer = go.layer };
            _board.transform.SetParent(transform, false);
            _board.AddComponent<MeshFilter>().sharedMesh = ToMesh(Clipboard3D.Build());
            _board.AddComponent<MeshRenderer>().sharedMaterial = Fabric();
            _board.SetActive(false);
            if (_elbow && _hand) FindPalm(bones);
            _info("Arbeitskleidung sitzt: Weste mit " + vest.Triangles.Count / 3 + " Dreiecken, Hemd " + parts + ", Schulter " + shoulderX.ToString("0.00") + "/" + shoulderY.ToString("0.00")
                + ", Huefte " + (bottom + 0.03f).ToString("0.00") + ", Handflaeche " + (_palm != null ? "gefunden" : "unbekannt") + ", Shader " + Fabric().shader.name);
        }

        /// <summary>Die feinste Stufe, die das Spiel auch anzeigt und bewegt. Ausgeschaltete Stufen haben weder Koerperform noch Haltung der Figur.</summary>
        private SkinnedMeshRenderer FindShirt()
        {
            var piece = Worn(Tops);
            return !piece ? null : piece.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMesh && !s.name.EndsWith("_Shadow"))
                .OrderByDescending(s => IsOn(s, piece)).ThenByDescending(s => Follows(s, piece)).ThenByDescending(s => s.sharedMesh.vertexCount).FirstOrDefault();
        }

        /// <summary>Ohne die Figur selbst, die beim Anziehen noch ausgeschaltet sein kann.</summary>
        private static bool IsOn(SkinnedMeshRenderer part, Transform piece)
        {
            if (!part.enabled) return false;
            for (var t = part.transform; t != piece; t = t.parent) if (!t.gameObject.activeSelf) return false;
            return true;
        }

        /// <summary>Haengt am Skelett der Figur statt an einem eigenen.</summary>
        private bool Follows(SkinnedMeshRenderer part, Transform piece) => part.bones.Any(b => b && b.IsChildOf(_looks.transform) && !b.IsChildOf(piece));

        /// <summary>
        /// Das Hemd hat vier Detailstufen mit leicht verschiedener Form, und das Spiel zeigt auch aus der Naehe groebere. Sichtbar bleibt nur die,
        /// nach der die Weste geschnitten ist; sonst drueckt eine andere durch.
        /// </summary>
        private string OneLevel(bool only)
        {
            var piece = _looks ? Worn(Tops) : null;
            if (!piece) return "fehlt";
            var parts = piece.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            string found = string.Join("/", parts.Select(p => p.name + " " + (p.sharedMesh ? p.sharedMesh.vertexCount : 0) + (IsOn(p, piece) ? "" : " aus") + (Follows(p, piece) ? "" : " starr") + (p == _shirt ? "*" : "")));
            var groups = piece.GetComponentsInChildren<LODGroup>(true);
            if (groups.Length > 0)
            {
                foreach (var g in groups) g.enabled = !only;
                foreach (var part in parts) part.forceRenderingOff = only && part != _shirt && part.shadowCastingMode != ShadowCastingMode.ShadowsOnly;
            }
            // Gezeichnet und gemessen mit gleich vielen Knochen je Punkt.
            if (only)
            {
                _shirt.quality = SkinQuality.Bone4;
                _shirt.enabled = true;
                for (var t = _shirt.transform; t != piece; t = t.parent) t.gameObject.SetActive(true);
            }
            return found;
        }

        /// <summary>Holt die Form des Oberteils in der jetzigen Haltung.</summary>
        private bool Bake(Matrix4x4 to)
        {
            _shirt.BakeMesh(_baked, true);
            int n = _baked.vertexCount;
            if (n == 0 || _points != null && _points.Length != n) return false;
            _points = _points ?? new V3[n];
            _normals = _normals ?? new V3[n];
            var m = to * _shirt.transform.localToWorldMatrix;
            _baked.GetVertices(_from);
            for (int i = 0; i < n; i++) _points[i] = Of(m.MultiplyPoint3x4(_from[i]));
            _baked.GetNormals(_from);
            if (_from.Count != n) { _baked.RecalculateNormals(); _baked.GetNormals(_from); }
            for (int i = 0; i < n; i++) _normals[i] = Of(m.MultiplyVector(_from[i])).Unit();
            return true;
        }

        private void MoveVest()
        {
            if (!_vest || !_vest.enabled || !_vest.isVisible || !_shirt) return;
            if (!Bake(_vest.transform.worldToLocalMatrix)) return;
            _tie.Follow(_points, _normals, _vestPoints, _vestNormals);
            for (int i = 0; i < _to.Length; i++) _to[i] = Of(_vestPoints[i]);
            _cloth.vertices = _to;
            for (int i = 0; i < _to.Length; i++) _to[i] = Of(_vestNormals[i]);
            _cloth.normals = _to;
        }

        private static Mesh ToMesh(Shape shape)
        {
            var mesh = new Mesh { name = "BetterTcgShop", indexFormat = shape.Points.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            mesh.vertices = shape.Points.Select(Of).ToArray();
            mesh.normals = shape.Normals.Select(Of).ToArray();
            mesh.uv = shape.U.Select((u, i) => new Vector2(u, shape.V[i])).ToArray();
            mesh.triangles = shape.Triangles.ToArray();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static V3 Of(Vector3 v) => new V3(v.x, v.y, v.z);
        private static Vector3 Of(V3 v) => new Vector3(v.X, v.Y, v.Z);

        private static Material Fabric()
        {
            if (_material) return _material;
            var shader = new[] { "Universal Render Pipeline/Lit", "Universal Render Pipeline/Simple Lit", "Universal Render Pipeline/Unlit", "Standard", "Sprites/Default" }.Select(Shader.Find).FirstOrDefault(s => s);
            if (!shader) throw new InvalidOperationException("Kein Shader gefunden");
            var texture = new Texture2D(Atlas.Size, Atlas.Size, TextureFormat.RGBA32, true) { name = "BetterTcgShopKleidung", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave, anisoLevel = 4 };
            var pixels = new Color32[Atlas.Size * Atlas.Size];
            using (var file = typeof(Outfit).Assembly.GetManifestResourceStream("kleidung.gz"))
            using (var raw = new System.IO.BufferedStream(new GZipStream(file, CompressionMode.Decompress), 1 << 16))
                for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32((byte)raw.ReadByte(), (byte)raw.ReadByte(), (byte)raw.ReadByte(), 255);
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            _material = new Material(shader) { name = "BetterTcgShopKleidung", hideFlags = HideFlags.HideAndDontSave };
            foreach (var p in new[] { "_BaseMap", "_MainTex" }) if (_material.HasProperty(p)) _material.SetTexture(p, texture);
            foreach (var p in new[] { "_BaseColor", "_Color" }) if (_material.HasProperty(p)) _material.SetColor(p, new Color(0.8f, 0.8f, 0.8f));
            if (_material.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", 0.15f);
            if (_material.HasProperty("_Metallic")) _material.SetFloat("_Metallic", 0f);
            if (_material.HasProperty("_Cull")) _material.SetFloat("_Cull", (float)CullMode.Off);
            return _material;
        }

        // ---------- Haltung ----------

        private void FindPalm(Transform[] bones)
        {
            Transform Finger(HumanBodyBones human, string name)
            {
                var t = _anim.isHuman ? _anim.GetBoneTransform(human) : null;
                return t ? t : bones.FirstOrDefault(b => string.Equals(b.name, name, StringComparison.OrdinalIgnoreCase));
            }
            Transform index = Finger(HumanBodyBones.LeftIndexProximal, "index_01_l"), little = Finger(HumanBodyBones.LeftLittleProximal, "pinky_01_l");
            if (!index || !little) return;
            Vector3 fingers = (index.position + little.position) / 2 - _hand.position, across = index.position - little.position;
            var palm = -Vector3.Cross(fingers, across);
            if (palm.sqrMagnitude < 1e-10f) return;
            _palm = Quaternion.Inverse(Quaternion.LookRotation(fingers, palm)) * _hand.rotation;
        }

        private void LateUpdate()
        {
            if (_broken) return;
            try { Pose(); MoveVest(); }
            catch (Exception e) { _broken = true; _info("Arbeitskleidung abgelegt: " + e); Drop(); }
        }

        private void Pose()
        {
            if (!_board || !_elbow || !_hand) return;
            // Zum Kistentragen braucht er beide Haende.
            bool wanted = _on && !_anim.GetBool("IsHoldingBox");
            _raised = Mathf.MoveTowards(_raised, wanted ? 1 : 0, Time.deltaTime / ArmTime);
            bool shown = wanted && _raised > 0.6f;
            if (_board.activeSelf != shown) _board.SetActive(shown);
            if (_raised <= 0) return;

            float w = Mathf.SmoothStep(0, 1, _raised);
            Vector3 up = Vector3.up, ahead = transform.forward, right = transform.right;
            Aim(_shoulder, _elbow, -up * 0.95f + ahead * 0.22f - right * 0.12f, w);
            Aim(_elbow, _hand, ahead * 0.85f + right * 0.42f + up * 0.12f, w);
            var tilt = Quaternion.LookRotation(ahead * 0.82f + up * 0.57f, up * 0.82f - ahead * 0.57f);
            // Die Hand greift das Brett schraeg von links unten.
            if (_palm != null) _hand.rotation = Quaternion.Slerp(_hand.rotation, Quaternion.LookRotation(ahead * 0.85f + right * 0.3f + up * 0.35f, up + right * 0.9f) * _palm.Value, w);
            _board.transform.SetPositionAndRotation(_hand.position + tilt * new Vector3(0.10f, 0.035f, 0.07f), tilt);
        }

        private static void Aim(Transform bone, Transform next, Vector3 to, float weight)
        {
            var turn = Quaternion.FromToRotation(next.position - bone.position, to);
            bone.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * bone.rotation;
        }

        private void Drop()
        {
            OneLevel(false);
            if (_vest) Destroy(_vest.gameObject);
            if (_cloth) Destroy(_cloth);
            if (_baked) Destroy(_baked);
            if (_board) { Destroy(_board.GetComponent<MeshFilter>().sharedMesh); Destroy(_board); }
            _vest = null;
            _board = null;
        }

        private void OnDestroy()
        {
            Drop();
            if (_own) Destroy(_own);
        }
    }
}
