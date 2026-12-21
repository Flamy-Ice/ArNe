using NUnit.Framework;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ArNe.Cameras.Tests
{
    public sealed class PlanarCameraBoundsTests
    {
        private Scene _preview;
        private UnityEngine.Camera _output;
        private CinemachineCamera _rig;
        private PlanarCameraBounds _bounds;

        [SetUp]
        public void SetUp()
        {
            _preview = EditorSceneManager.NewPreviewScene();
            var outputObject = new GameObject("Output");
            var rigObject = new GameObject("Rig");
            SceneManager.MoveGameObjectToScene(outputObject, _preview);
            SceneManager.MoveGameObjectToScene(rigObject, _preview);
            _output = outputObject.AddComponent<UnityEngine.Camera>();
            _output.fieldOfView = 25f;
            _rig = rigObject.AddComponent<CinemachineCamera>();
            _bounds = rigObject.AddComponent<PlanarCameraBounds>();
        }

        [TearDown]
        public void TearDown()
        {
            EditorSceneManager.ClosePreviewScene(_preview);
        }

        [TestCase(16f / 9f, -23f, -2f)]
        [TestCase(16f / 9f, 23f, 10f)]
        [TestCase(21f / 9f, -23f, -2f)]
        [TestCase(21f / 9f, 23f, 10f)]
        public void FinalizeKeepsBothViewportCornersInsideThePlayPlane(float aspect, float x, float y)
        {
            _output.aspect = aspect;
            var position = new Vector3(x, y, -16.9f);

            var constrained = Constrain(position, CinemachineCore.Stage.Finalize);
            _output.transform.position = constrained;
            var bottomLeft = _output.ViewportToWorldPoint(new Vector3(0f, 0f, -position.z));
            var topRight = _output.ViewportToWorldPoint(new Vector3(1f, 1f, -position.z));

            Assert.That(bottomLeft.x, Is.GreaterThanOrEqualTo(-24.001f));
            Assert.That(bottomLeft.y, Is.GreaterThanOrEqualTo(-3.001f));
            Assert.That(topRight.x, Is.LessThanOrEqualTo(24.001f));
            Assert.That(topRight.y, Is.LessThanOrEqualTo(11.001f));
            Assert.That(constrained.z, Is.EqualTo(position.z));
        }

        [Test]
        public void AnAxisNarrowerThanTheViewportCentersWithoutChangingDepth()
        {
            var serialized = new SerializedObject(_bounds);
            serialized.FindProperty("_worldBounds").rectValue = new Rect(1f, -2f, 4f, 4f);
            serialized.ApplyModifiedPropertiesWithoutUndo();
            _output.aspect = 21f / 9f;

            var constrained = Constrain(new Vector3(15f, 7f, -16.9f), CinemachineCore.Stage.Finalize);

            Assert.That(constrained, Is.EqualTo(new Vector3(3f, 0f, -16.9f)));
        }

        [Test]
        public void BodyStageLeavesTheCompositionHistoryUntouched()
        {
            var position = new Vector3(24f, 11f, -16.9f);

            var unchanged = Constrain(position, CinemachineCore.Stage.Body);

            Assert.That(unchanged, Is.EqualTo(position));
        }

        private Vector3 Constrain(Vector3 position, CinemachineCore.Stage stage)
        {
            var state = CameraState.Default;
            state.Lens = LensSettings.FromCamera(_output);
            state.RawPosition = position;
            _bounds.InvokePostPipelineStageCallback(_rig, stage, ref state, 0f);
            return state.GetFinalPosition();
        }
    }
}
