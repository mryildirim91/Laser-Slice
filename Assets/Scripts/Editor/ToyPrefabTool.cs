using System.IO;
using LaserSlice.Gameplay;
using UnityEditor;
using UnityEngine;

namespace LaserSlice.Editor
{
    // Makes a toy prefab from each pack prop in the table, as a variant of the pack's prefab. A toy that already
    // exists is left alone, so tuning is never overwritten: delete its prefab to build it again.
    public static class ToyPrefabTool
    {
        private const string PACK_FOLDER = "Assets/Low-Poly_Mega_Pack/Prefabs";
        private const string TOYS_FOLDER = "Assets/Prefabs/Toys";
        private const string PIECE_MATERIAL_PATH = "Assets/Settings/Piece.physicMaterial";
        private const string PIECE_LAYER = "Piece";

        private const string TOYS = "Toys-Low_Poly_Big_Pack";
        private const string FOOD = "Food-Low_Poly_Big_Pack";
        private const string ITEMS = "Items-Low_Poly_Big_Pack";
        private const string SPORTS = "Sports_equipment-Low_Poly_Big_Pack";

        // Name, pack prefab, the root rotation that turns the chosen side to the camera, and width in board units.
        // The odd angles tilt a toy to where it rests without rocking.
        private static readonly (string Name, string Source, Vector3 View, float Width)[] TABLE =
        {
            ("Dice", TOYS + "/dice", new Vector3(0f, 0f, 0f), 1.2f),
            ("Pencil", TOYS + "/pencil", new Vector3(0f, 90f, 0f), 5f),
            ("BeachBall", TOYS + "/beachBall", new Vector3(0f, 0f, 0f), 2.4f),
            ("Chocolate", FOOD + "/chocolate", new Vector3(0f, 90f, -90f), 3.6f),
            ("Loaf", FOOD + "/loaf", new Vector3(0f, 90f, 0f), 5f),
            ("CheeseWedge", FOOD + "/cheese_part", new Vector3(-67.5f, 90f, -90f), 2f),
            ("MilkCarton", FOOD + "/milkPack", new Vector3(0f, 90f, 0f), 1.1f),
            ("PizzaSlice", FOOD + "/pizzaSlice", new Vector3(-88.5f, 90f, -90f), 2.4f),
            ("Cookie", FOOD + "/cookie", new Vector3(-90f, 0f, 0f), 1.2f),
            ("WatermelonSlice", FOOD + "/watermelon_part", new Vector3(7f, 90f, 0f), 2.8f),
            ("Orange", FOOD + "/orange", new Vector3(0f, 0f, 0f), 1.2f),
            ("Lemon", FOOD + "/lemon", new Vector3(-9f, 90f, 0f), 1.6f),
            ("Watermelon", FOOD + "/watermelon", new Vector3(6.8f, 90f, 0f), 3.4f),
            ("SoccerBall", SPORTS + "/soccer_ball", new Vector3(0f, 0f, 0f), 1.8f),
            ("BowlingPin", SPORTS + "/bowling_pin", new Vector3(0f, 0f, 0f), 0.9f),
            ("Surfboard", SPORTS + "/surfboard", new Vector3(0f, 90f, -90f), 6f),
            ("RugbyBall", SPORTS + "/rugby_ball", new Vector3(0f, 90f, 0f), 2.4f),
            ("HockeyPuck", SPORTS + "/hockey_puck", new Vector3(0f, 0f, 0f), 1.6f),
            ("WoodenBox", ITEMS + "/wooden_box", new Vector3(0f, 0f, 0f), 1.2f),
            ("Barrel", ITEMS + "/barrel", new Vector3(0f, 0f, 0f), 1.6f),
            ("GoldBar", ITEMS + "/gold_bar", new Vector3(0f, 90f, 0f), 2f),
            ("Diamond", ITEMS + "/diamond_blue", new Vector3(0f, 0f, 0f), 1.6f)
        };

        [MenuItem("Laser Slice/Build Toy Prefabs")]
        private static void BuildAll()
        {
            var built = 0;
            foreach (var row in TABLE)
            {
                var path = $"{TOYS_FOLDER}/{row.Name}.prefab";
                if (!File.Exists(path))
                {
                    Build(row.Name, $"{PACK_FOLDER}/{row.Source}.prefab", row.View, row.Width, path);
                    built++;
                }
            }

            Debug.Log($"Built {built} toy prefabs. The other {TABLE.Length - built} already exist.");
        }

        private static void Build(string name, string sourcePath, Vector3 view, float width, string path)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            var model = AssetImporter.GetAtPath(
                AssetDatabase.GetAssetPath(source.GetComponentInChildren<MeshFilter>().sharedMesh)) as ModelImporter;
            // Cutting reads the mesh.
            if (!model.isReadable)
            {
                model.isReadable = true;
                model.SaveAndReimport();
            }

            // An instance of the pack prefab, so that what is saved from it is a variant.
            var root = (GameObject)PrefabUtility.InstantiatePrefab(source);
            root.name = name;
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.Euler(view));
            var toy = root.GetComponentInChildren<MeshRenderer>().gameObject;
            root.transform.localScale *= width / DrawnBounds(toy).size.x;
            // The pack's models are not all centred, and a toy off the board plane would be cut off centre.
            toy.transform.position -= DrawnBounds(toy).center;
            toy.layer = LayerMask.NameToLayer(PIECE_LAYER);

            // A box or sphere would stay whole when the toy is cut.
            foreach (var other in root.GetComponentsInChildren<Collider>())
            {
                if (other is not MeshCollider)
                {
                    Object.DestroyImmediate(other);
                }
            }

            if (!toy.TryGetComponent<MeshCollider>(out var collider))
            {
                collider = toy.AddComponent<MeshCollider>();
            }

            collider.sharedMesh = toy.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
            collider.sharedMaterial = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(PIECE_MATERIAL_PATH);
            toy.AddComponent<CuttableBody>();

            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
        }

        // Measured from the vertices, because the renderer's bounds are too large for a tilted mesh.
        private static Bounds DrawnBounds(GameObject toy) => GeometryUtility.CalculateBounds(
            toy.GetComponent<MeshFilter>().sharedMesh.vertices, toy.transform.localToWorldMatrix);
    }
}
