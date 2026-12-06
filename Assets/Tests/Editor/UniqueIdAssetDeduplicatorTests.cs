using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using AtMycelia.EditorExt;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityObj = UnityEngine.Object;

namespace AtMycelia.Tests
{
    /// <summary>
    /// Covers ScriptableObject and prefab assets.
    /// </summary>
    public class UniqueIdAssetDeduplicatorTests
    {
        private const string FolderName = "__UidAssetTestsTemp";
        private const string Folder = "Assets/" + FolderName;

        private readonly List<UniqueIdChange> _changes = new List<UniqueIdChange>();

        [SetUp]
        public void SetUp()
        {
            AssetDatabase.DeleteAsset(Folder);
            AssetDatabase.CreateFolder("Assets", FolderName);
            _changes.Clear();
            UniqueIdSignals.UidsReset += OnUidsReset;
        }

        [TearDown]
        public void TearDown()
        {
            UniqueIdSignals.UidsReset -= OnUidsReset;
            UniqueIdAssetPostprocessor.Suspended = false;
            AssetDatabase.DeleteAsset(Folder);
        }

        private void OnUidsReset(IReadOnlyList<UniqueIdChange> changes)
        {
            _changes.AddRange(changes);
        }

        #region ScriptableObjects
        [Test]
        public void NewAsset_IsStamped_AndKeepsItsId()
        {
            DummyUidAsset asset = CreateAsset("Foo", "id-a");

            Assert.AreEqual("id-a", asset.UniqueId);
            Assert.AreEqual(GuidOf(asset), asset.UniqueIdOwnerGuid);
            Assert.AreEqual(0, _changes.Count);
        }

        [Test]
        public void DuplicatedAsset_GetsNewId_OriginalKeepsIts()
        {
            CreateAsset("Foo", "id-a");

            Assert.IsTrue(AssetDatabase.CopyAsset($"{Folder}/Foo.asset", $"{Folder}/Foo 1.asset"));

            DummyUidAsset copy = Load("Foo 1");
            Assert.AreEqual("id-a", Load("Foo").UniqueId);
            Assert.AreNotEqual("id-a", copy.UniqueId);
            Assert.AreEqual(GuidOf(copy), copy.UniqueIdOwnerGuid);
            Assert.AreEqual(1, _changes.Count);
            Assert.AreSame(copy, _changes[0].Target);
            string fileText = File.ReadAllText($"{Folder}/Foo 1.asset");
            StringAssert.Contains(copy.UniqueId, fileText, "The new id should be saved.");
            StringAssert.Contains(GuidOf(copy), fileText, "The new stamp should be saved.");
        }

        [Test]
        public void UnstampedAssets_SharingAnId_OneKeepsIt_WithWarning()
        {
            UniqueIdAssetPostprocessor.Suspended = true;
            CreateAsset("Foo 1", "id-a");
            CreateAsset("Foo", "id-a");
            CreateAsset("Foo 2", "id-a");
            UniqueIdAssetPostprocessor.Suspended = false;
            LogAssert.Expect(LogType.Warning, new Regex("Kept it in: .*/Foo\\.asset"));

            Process("Foo 1.asset", "Foo.asset", "Foo 2.asset");

            Assert.AreEqual("id-a", Load("Foo").UniqueId);
            Assert.AreNotEqual("id-a", Load("Foo 1").UniqueId);
            Assert.AreNotEqual("id-a", Load("Foo 2").UniqueId);
            Assert.AreNotEqual(Load("Foo 1").UniqueId, Load("Foo 2").UniqueId);
            Assert.AreEqual(GuidOf(Load("Foo")), Load("Foo").UniqueIdOwnerGuid);
            Assert.AreEqual(2, _changes.Count);
        }

        [Test]
        public void DuplicateOfUnstampedAsset_LeavesOriginalAlone()
        {
            UniqueIdAssetPostprocessor.Suspended = true;
            CreateAsset("Zed", "id-a");
            UniqueIdAssetPostprocessor.Suspended = false;

            // Sorts before the original, so only being the imported one marks it as new
            AssetDatabase.CopyAsset($"{Folder}/Zed.asset", $"{Folder}/Abc.asset");

            Assert.AreEqual("id-a", Load("Zed").UniqueId);
            Assert.AreNotEqual("id-a", Load("Abc").UniqueId);
        }

        [Test]
        public void StampPointingNowhere_KeepsId()
        {
            UniqueIdAssetPostprocessor.Suspended = true;
            CreateAsset("Foo", "id-a", "0123456789abcdef0123456789abcdef");
            UniqueIdAssetPostprocessor.Suspended = false;

            Process("Foo.asset");

            Assert.AreEqual("id-a", Load("Foo").UniqueId);
            Assert.AreEqual(GuidOf(Load("Foo")), Load("Foo").UniqueIdOwnerGuid);
        }

        [Test]
        public void InMemoryCopy_IsNotChanged()
        {
            DummyUidAsset copy = UnityObj.Instantiate(CreateAsset("Foo", "id-a"));
            try
            {
                Assert.IsFalse(UniqueIdResetContextMenu.CanReset(copy));
                UniqueIdResetContextMenu.Reset(copy);
                Assert.AreEqual("id-a", copy.UniqueId);
            }
            finally
            {
                UnityObj.DestroyImmediate(copy);
            }
        }

        [Test]
        public void ContextMenuReset_GivesNewId()
        {
            DummyUidAsset asset = CreateAsset("Foo", "id-a");

            UniqueIdResetContextMenu.Reset(asset);

            Assert.AreNotEqual("id-a", asset.UniqueId);
            Assert.AreEqual(1, _changes.Count);
        }
        #endregion

        #region Prefabs
        [Test]
        public void DuplicatedPrefab_GetsNewIdsThroughout_OriginalKeepsIts()
        {
            SavePrefab("Source", "id-root", "id-child");

            AssetDatabase.CopyAsset($"{Folder}/Source.prefab", $"{Folder}/Copy.prefab");

            CollectionAssert.AreEqual(new[] { "id-root", "id-child" }, IdsIn("Source"));
            string[] copyIds = IdsIn("Copy");
            Assert.AreNotEqual("id-root", copyIds[0]);
            Assert.AreNotEqual("id-child", copyIds[1]);
            Assert.AreEqual(2, _changes.Count);
        }

        [Test]
        public void NewVariant_GetsNewIdsThroughout_BaseKeepsIts()
        {
            SavePrefab("Source", "id-root", "id-child");

            SaveVariant("Source", "Variant");

            CollectionAssert.AreEqual(new[] { "id-root", "id-child" }, IdsIn("Source"));
            string[] variantIds = IdsIn("Variant");
            Assert.AreNotEqual("id-root", variantIds[0]);
            Assert.AreNotEqual("id-child", variantIds[1]);

            AssetDatabase.ImportAsset($"{Folder}/Variant.prefab", ImportAssetOptions.ForceUpdate);
            CollectionAssert.AreEqual(variantIds, IdsIn("Variant"), "Reimporting changes nothing.");
        }

        [Test]
        public void UnstampedBaseAndVariant_BaseKeepsIds()
        {
            UniqueIdAssetPostprocessor.Suspended = true;
            SavePrefab("Source", "id-root", "id-child");
            SaveVariant("Source", "AVariant");
            UniqueIdAssetPostprocessor.Suspended = false;
            LogAssert.Expect(LogType.Warning, new Regex("Kept it in: .*/Source\\.prefab"));
            LogAssert.Expect(LogType.Warning, new Regex("Kept it in: .*/Source\\.prefab"));

            Process("AVariant.prefab", "Source.prefab");

            CollectionAssert.AreEqual(new[] { "id-root", "id-child" }, IdsIn("Source"));
            string[] variantIds = IdsIn("AVariant");
            Assert.AreNotEqual("id-root", variantIds[0]);
            Assert.AreNotEqual("id-child", variantIds[1]);
        }

        [Test]
        public void UnstampedVariant_WithItsOwnId_KeepsIt_OnceBaseIsStamped()
        {
            UniqueIdAssetPostprocessor.Suspended = true;
            SavePrefab("Source", "id-root", "id-child");
            SaveVariant("Source", "Variant");
            GameObject variant = LoadPrefab("Variant");
            var variantRoot = variant.GetComponent<DummyUidBehaviour>();
            variantRoot.UniqueId = "id-own";
            PrefabUtility.RecordPrefabInstancePropertyModifications(variantRoot);
            PrefabUtility.SavePrefabAsset(variant);
            UniqueIdAssetPostprocessor.Suspended = false;
            // The variant still shares the child's id
            LogAssert.Expect(LogType.Warning, new Regex("Kept it in: .*/Source\\.prefab"));

            Process("Source.prefab");
            Process("Variant.prefab");

            Assert.AreEqual("id-own", IdsIn("Variant")[0]);
        }

        [Test]
        public void InstantiatingPrefab_ChangesNeitherAssetNorInstance()
        {
            GameObject prefab = SavePrefab("Source", "id-root", "id-child");
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                Assert.AreEqual("id-root", instance.GetComponent<DummyUidBehaviour>().UniqueId);
                CollectionAssert.AreEqual(new[] { "id-root", "id-child" }, IdsIn("Source"));
            }
            finally
            {
                UnityObj.DestroyImmediate(instance);
            }
        }

        [Test]
        public void NestedInstances_ShareOrOwnTheirIds()
        {
            GameObject inner = SavePrefab("Inner", "id-inner", "id-inner-child");
            var outer = new GameObject("Outer");
            try
            {
                outer.AddComponent<DummyUidBehaviour>().UniqueId = "id-outer";
                PrefabUtility.InstantiatePrefab(inner, outer.transform);
                var second = (GameObject)PrefabUtility.InstantiatePrefab(inner, outer.transform);
                var secondRoot = second.GetComponent<DummyUidBehaviour>();
                secondRoot.UniqueId = "id-second";
                PrefabUtility.RecordPrefabInstancePropertyModifications(secondRoot);
                PrefabUtility.SaveAsPrefabAsset(outer, $"{Folder}/Outer.prefab");
            }
            finally
            {
                UnityObj.DestroyImmediate(outer);
            }

            CollectionAssert.AreEqual(
                new[] { "id-outer", "id-inner", "id-inner-child", "id-second", "id-inner-child" },
                IdsIn("Outer"), "Nothing should change on first import.");

            AssetDatabase.CopyAsset($"{Folder}/Outer.prefab", $"{Folder}/OuterCopy.prefab");

            string[] copyIds = IdsIn("OuterCopy");
            Assert.AreNotEqual("id-outer", copyIds[0]);
            Assert.AreEqual("id-inner", copyIds[1], "Unmodified nested instances keep sharing.");
            Assert.AreEqual("id-inner-child", copyIds[2]);
            Assert.AreNotEqual("id-second", copyIds[3], "The outer prefab owns this one.");
            Assert.AreEqual("id-inner-child", copyIds[4]);
            Assert.AreEqual("id-outer", IdsIn("Outer")[0]);
            Assert.AreEqual("id-second", IdsIn("Outer")[3]);
            CollectionAssert.AreEqual(new[] { "id-inner", "id-inner-child" }, IdsIn("Inner"));

            SaveVariant("Outer", "OuterVariant");

            string[] variantIds = IdsIn("OuterVariant");
            Assert.AreNotEqual("id-outer", variantIds[0]);
            Assert.AreEqual("id-inner", variantIds[1]);
            Assert.AreEqual("id-inner-child", variantIds[2]);
            Assert.AreNotEqual("id-second", variantIds[3]);
        }
        #endregion

        #region Scenes
        [Test]
        public void SavedScene_IsLeftToTheSceneDeduplicator()
        {
            var holder = new GameObject("InScene");
            try
            {
                holder.AddComponent<DummyUidBehaviour>().UniqueId = "id-a";

                // As a copy, so that whatever scene is open stays as it was. Saving imports
                // the file, and any error logged along the way fails the test.
                Assert.IsTrue(EditorSceneManager.SaveScene(SceneManager.GetActiveScene(),
                    $"{Folder}/Scene.unity", true));
                Process("Scene.unity");

                LogAssert.NoUnexpectedReceived();
            }
            finally
            {
                UnityObj.DestroyImmediate(holder);
            }
        }
        #endregion

        #region Helpers
        private static DummyUidAsset CreateAsset(string name, string id, string ownerGuid = "")
        {
            var asset = ScriptableObject.CreateInstance<DummyUidAsset>();
            asset.UniqueId = id;
            asset.UniqueIdOwnerGuid = ownerGuid;
            string path = $"{Folder}/{name}.asset";
            AssetDatabase.CreateAsset(asset, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return Load(name);
        }

        private static DummyUidAsset Load(string name)
        {
            return AssetDatabase.LoadAssetAtPath<DummyUidAsset>($"{Folder}/{name}.asset");
        }

        private static string GuidOf(UnityObj asset)
        {
            return AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
        }

        private static GameObject SavePrefab(string name, string rootId, string childId)
        {
            var root = new GameObject(name);
            try
            {
                root.AddComponent<DummyUidBehaviour>().UniqueId = rootId;
                var child = new GameObject("Child");
                child.transform.SetParent(root.transform);
                child.AddComponent<DummyUidBehaviour>().UniqueId = childId;
                PrefabUtility.SaveAsPrefabAsset(root, $"{Folder}/{name}.prefab");
            }
            finally
            {
                UnityObj.DestroyImmediate(root);
            }

            return LoadPrefab(name);
        }

        private static void SaveVariant(string baseName, string variantName)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(baseName));
            try
            {
                PrefabUtility.SaveAsPrefabAsset(instance, $"{Folder}/{variantName}.prefab");
            }
            finally
            {
                UnityObj.DestroyImmediate(instance);
            }

            Assert.AreEqual(PrefabAssetType.Variant,
                PrefabUtility.GetPrefabAssetType(LoadPrefab(variantName)));
        }

        private static GameObject LoadPrefab(string name)
        {
            return AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab");
        }

        private static string[] IdsIn(string prefabName)
        {
            var holders = LoadPrefab(prefabName).GetComponentsInChildren<DummyUidBehaviour>(true);
            var result = new string[holders.Length];
            for (int i = 0; i < holders.Length; i++)
            {
                result[i] = holders[i].UniqueId;
            }

            return result;
        }

        private static void Process(params string[] fileNames)
        {
            var paths = new string[fileNames.Length];
            for (int i = 0; i < fileNames.Length; i++)
            {
                paths[i] = $"{Folder}/{fileNames[i]}";
            }

            UniqueIdAssetDeduplicator.ProcessBatch(paths);
        }
        #endregion
    }
}
