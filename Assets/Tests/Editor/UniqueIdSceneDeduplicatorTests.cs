using System;
using System.Collections;
using System.Collections.Generic;
using AtMycelia.EditorExt;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;
using UnityObj = UnityEngine.Object;

namespace AtMycelia.Tests
{
    /// <summary>
    /// Covers scene and prefab stage objects: copies get new ids, originals keep theirs.
    /// </summary>
    public class UniqueIdSceneDeduplicatorTests
    {
        private const string FolderName = "__UidSceneTestsTemp";
        private const string Folder = "Assets/" + FolderName;

        private readonly List<GameObject> _toDestroy = new List<GameObject>();
        private DummyUidBehaviour _original;
        private string _originalId;

        [SetUp]
        public void SetUp()
        {
            _original = NewObject("UidSceneTests_Original").AddComponent<DummyUidBehaviour>();
            _original.ForceResetUid();
            _originalId = _original.UniqueId;
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < _toDestroy.Count; i++)
            {
                if (_toDestroy[i] != null)
                {
                    UnityObj.DestroyImmediate(_toDestroy[i]);
                }
            }

            _toDestroy.Clear();
            AssetDatabase.DeleteAsset(Folder);
        }

        private GameObject NewObject(string name)
        {
            var result = new GameObject(name);
            _toDestroy.Add(result);
            return result;
        }

        private DummyUidBehaviour DuplicateOriginal()
        {
            GameObject copy = UnityObj.Instantiate(_original.gameObject);
            _toDestroy.Add(copy);
            return copy.GetComponent<DummyUidBehaviour>();
        }

        [Test]
        public void Copy_GetsNewId_OriginalKeepsIts()
        {
            DummyUidBehaviour copy = DuplicateOriginal();
            Assert.AreEqual(_originalId, copy.UniqueId, "Precondition: copying copies the id.");

            var changes = UniqueIdSceneDeduplicator.Deduplicate(copy.gameObject);

            Assert.AreEqual(1, changes.Count);
            Assert.AreSame(copy, changes[0].Target);
            Assert.AreEqual(_originalId, changes[0].PreviousId);
            Assert.AreEqual(copy.UniqueId, changes[0].NewId);
            Assert.AreNotEqual(_originalId, copy.UniqueId);
            Assert.AreEqual(_originalId, _original.UniqueId);
        }

        [Test]
        public void UnsharedId_IsLeftAlone()
        {
            var changes = UniqueIdSceneDeduplicator.Deduplicate(_original.gameObject);

            Assert.AreEqual(0, changes.Count);
            Assert.AreEqual(_originalId, _original.UniqueId);
        }

        [Test]
        public void NestedCopy_GetsNewId()
        {
            GameObject parent = NewObject("UidSceneTests_Parent");
            DummyUidBehaviour copy = DuplicateOriginal();
            copy.transform.SetParent(parent.transform);

            UniqueIdSceneDeduplicator.Deduplicate(parent);

            Assert.AreNotEqual(_originalId, copy.UniqueId);
            Assert.AreEqual(_originalId, _original.UniqueId);
        }

        [Test]
        public void InMemoryObject_IsNotChanged()
        {
            DummyUidBehaviour copy = DuplicateOriginal();
            copy.gameObject.hideFlags = HideFlags.HideAndDontSave;

            UniqueIdSceneDeduplicator.Deduplicate(copy.gameObject);

            Assert.AreEqual(_originalId, copy.UniqueId);
        }

        [UnityTest]
        public IEnumerator CreationWithUndo_IsHandled_AndUndoesCleanly()
        {
            // How duplicating or pasting in the Hierarchy reaches the deduplicator
            Undo.IncrementCurrentGroup();
            DummyUidBehaviour copy = DuplicateOriginal();
            GameObject copyObject = copy.gameObject;
            Undo.RegisterCreatedObjectUndo(copyObject, "Duplicate (test)");

            yield return WaitForNewId(copy, _originalId);

            Assert.AreNotEqual(_originalId, copy.UniqueId);
            Assert.AreEqual(_originalId, _original.UniqueId);

            Undo.PerformUndo();

            Assert.IsTrue(copyObject == null,
                "One undo should remove the copy, not leave it with the original's id.");
            Assert.AreEqual(_originalId, _original.UniqueId);
        }

        [UnityTest]
        public IEnumerator PrefabInstances_FirstSharesAssetId_SecondGetsItsOwn()
        {
            GameObject prefab = SaveOriginalAsPrefab();
            string assetId = prefab.GetComponent<DummyUidBehaviour>().UniqueId;
            UnityObj.DestroyImmediate(_original.gameObject);

            DummyUidBehaviour first = InstantiateWithUndo(prefab);
            yield return null;
            yield return null;
            Assert.AreEqual(assetId, first.UniqueId);

            DummyUidBehaviour second = InstantiateWithUndo(prefab);
            yield return WaitForNewId(second, assetId);

            Assert.AreNotEqual(assetId, second.UniqueId);
            Assert.AreEqual(assetId, first.UniqueId);
            Assert.AreEqual(assetId, prefab.GetComponent<DummyUidBehaviour>().UniqueId);
            PropertyModification[] modifications =
                PrefabUtility.GetPropertyModifications(second.gameObject);
            Assert.IsTrue(Array.Exists(modifications, elem => elem.value == second.UniqueId),
                "The new id should be saved as an override.");
        }

        [Test]
        public void PrefabStage_CopyGetsNewId_OriginalKeepsIts()
        {
            SaveOriginalAsPrefab();
            PrefabStage stage = PrefabStageUtility.OpenPrefab($"{Folder}/Source.prefab");
            try
            {
                var inStage = stage.prefabContentsRoot.GetComponent<DummyUidBehaviour>();
                GameObject copy = UnityObj.Instantiate(inStage.gameObject,
                    stage.prefabContentsRoot.transform);
                var copied = copy.GetComponent<DummyUidBehaviour>();

                UniqueIdSceneDeduplicator.Deduplicate(copy);

                Assert.AreNotEqual(_originalId, copied.UniqueId);
                Assert.AreEqual(_originalId, inStage.UniqueId);
            }
            finally
            {
                stage.ClearDirtiness();
                StageUtility.GoToMainStage();
            }
        }

        private GameObject SaveOriginalAsPrefab()
        {
            AssetDatabase.CreateFolder("Assets", FolderName);
            return PrefabUtility.SaveAsPrefabAsset(_original.gameObject, $"{Folder}/Source.prefab");
        }

        private DummyUidBehaviour InstantiateWithUndo(GameObject prefab)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            _toDestroy.Add(instance);
            Undo.RegisterCreatedObjectUndo(instance, "Instantiate (test)");
            return instance.GetComponent<DummyUidBehaviour>();
        }

        private static IEnumerator WaitForNewId(DummyUidBehaviour target, string oldId)
        {
            const int maxFramesToWait = 10;
            for (int i = 0; i < maxFramesToWait && target.UniqueId == oldId; i++)
            {
                yield return null;
            }
        }
    }
}
