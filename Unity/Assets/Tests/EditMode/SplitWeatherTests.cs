using GolfArcade.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace GolfArcade.Tests
{
    /// 11-27: on a tennis TV split between two players the weather fell only round the left half's camera.
    public sealed class SplitWeatherTests
    {
        [Test]
        public void ASecondCameraGetsItsOwnFallsOnceOnly()
        {
            LogAssert.ignoreFailingMessages = true;   // (the weather's volumes drop their colliders with Destroy, which edit mode logs)
            var root = new GameObject("split weather test");
            try
            {
                var view = WeatherView.Create(root.transform, null);
                int before = view.GetComponentsInChildren<ParticleSystem>(true).Length;
                var cam = new GameObject("second").AddComponent<Camera>(); cam.transform.SetParent(root.transform);
                view.AlsoFollow(cam);
                int after = view.GetComponentsInChildren<ParticleSystem>(true).Length;
                Assert.AreEqual(before + 5, after, "rain, snow, ash, embers and splashes for the second half");
                view.AlsoFollow(cam); view.AlsoFollow(null); view.AlsoFollow(cam);
                Assert.AreEqual(after, view.GetComponentsInChildren<ParticleSystem>(true).Length, "built once");
                view.Restore();
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
