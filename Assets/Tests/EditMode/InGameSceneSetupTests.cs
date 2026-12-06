using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// InGameScene의 1P·2P 라벨과 합체 Material 설정이 맞는지 확인한다 (S-603, D-021).
/// 합체 Material의 좌우는 플레이어 캡슐 메시의 UV로 실제 왼쪽(-X)·오른쪽(+X) 면에 칠해지는 색을 본다.
/// </summary>
public class InGameSceneSetupTests
{
    private const string IN_GAME_SCENE_PATH = "Assets/Scenes/InGameScene.unity";
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float COLOR_TOLERANCE = 0.01f;

    private Scene scene;
    private bool wasInHierarchy;
    private bool loadedByTest;

    [OneTimeSetUp]
    public void OpenScene()
    {
        scene = SceneManager.GetSceneByPath(IN_GAME_SCENE_PATH);
        wasInHierarchy = scene.IsValid();
        loadedByTest = !scene.isLoaded;
        if (loadedByTest)
            scene = EditorSceneManager.OpenScene(IN_GAME_SCENE_PATH, OpenSceneMode.Additive);
    }

    [OneTimeTearDown]
    public void CloseScene()
    {
        // 테스트 전 상태로 되돌린다. 남은 씬이 하나뿐이면 닫을 수 없으므로 그대로 둔다.
        if (!loadedByTest || SceneManager.sceneCount <= 1)
            return;

        Assert.IsTrue(EditorSceneManager.CloseScene(scene, !wasInHierarchy), "InGameScene을 닫지 못했습니다.");
    }

    private List<T> FindInScene<T>() where T : Component
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .ToList();
    }

    private CoopPlayerVisuals GetVisuals()
    {
        List<CoopPlayerVisuals> visuals = FindInScene<CoopPlayerVisuals>();
        Assert.AreEqual(1, visuals.Count, "CoopPlayerVisuals는 씬에 하나");
        return visuals[0];
    }

    private static T GetField<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, FIELD_FLAGS).GetValue(target);
    }

    [Test]
    public void Visuals_ReferencesSceneCoopControllerAndPlayerRenderers()
    {
        CoopPlayerVisuals visuals = GetVisuals();
        CoopController coop = FindInScene<CoopController>().Single();

        Assert.AreSame(coop, GetField<CoopController>(visuals, "coopController"));
        Assert.AreSame(GetField<Transform>(coop, "player1").GetComponent<Renderer>(), GetField<Renderer>(visuals, "player1Renderer"));
        Assert.AreSame(GetField<Transform>(coop, "player2").GetComponent<Renderer>(), GetField<Renderer>(visuals, "player2Renderer"));
    }

    [TestCase("player1Label", "player1Renderer", "1P")]
    [TestCase("player2Label", "player2Renderer", "2P")]
    public void Label_ShowsPlayerNameInPlayerColor(string labelField, string rendererField, string expectedText)
    {
        CoopPlayerVisuals visuals = GetVisuals();
        var label = GetField<TMP_Text>(visuals, labelField);
        Color playerColor = GetField<Renderer>(visuals, rendererField).sharedMaterial.GetColor("_BaseColor");

        Assert.IsNotNull(label);
        Assert.AreEqual(expectedText, label.text);
        AssertColor(playerColor, label.color, "글자 색은 플레이어 색");
    }

    [TestCase("mergedPlayer1Left", "player1Renderer", "player2Renderer")]
    [TestCase("mergedPlayer2Left", "player2Renderer", "player1Renderer")]
    public void MergedMaterial_PaintsLeftAndRightHalvesOfPlayerMesh(string materialField, string leftRendererField, string rightRendererField)
    {
        CoopPlayerVisuals visuals = GetVisuals();
        var merged = GetField<Material>(visuals, materialField);
        var leftRenderer = GetField<Renderer>(visuals, leftRendererField);
        Color leftColor = leftRenderer.sharedMaterial.GetColor("_BaseColor");
        Color rightColor = GetField<Renderer>(visuals, rightRendererField).sharedMaterial.GetColor("_BaseColor");
        Assert.IsNotNull(merged, materialField);

        Mesh mesh = leftRenderer.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] vertices = mesh.vertices;
        Vector2[] uvs = mesh.uv;
        int leftmost = 0;
        int rightmost = 0;
        for (int i = 1; i < vertices.Length; i++)
        {
            if (vertices[i].x < vertices[leftmost].x) leftmost = i;
            if (vertices[i].x > vertices[rightmost].x) rightmost = i;
        }

        AssertColor(leftColor, SampleBaseColor(merged, uvs[leftmost]), "왼쪽(-X) 면");
        AssertColor(rightColor, SampleBaseColor(merged, uvs[rightmost]), "오른쪽(+X) 면");
    }

    [Test]
    public void InGameNetwork_ReferencesSceneControllers()
    {
        // S-402: 온라인 인게임 동기화는 씬의 CoopController·StageController·ObstacleSpawner를 전환한다.
        List<InGameNetwork> networks = FindInScene<InGameNetwork>();
        Assert.AreEqual(1, networks.Count, "InGameNetwork는 씬에 하나");

        Assert.AreSame(FindInScene<CoopController>().Single(), GetField<CoopController>(networks[0], "coopController"));
        Assert.AreSame(FindInScene<StageController>().Single(), GetField<StageController>(networks[0], "stageController"));
        Assert.AreSame(FindInScene<ObstacleSpawner>().Single(), GetField<ObstacleSpawner>(networks[0], "obstacleSpawner"));
    }

    [Test]
    public void Scene_HasNoLobbyOrNetworkSingletons()
    {
        // S-702: 인게임 씬은 LobbyScene에 Additive로 더해지므로, 불러오고 내려도 NetworkManager·SteamBootstrap·SteamLobby·흐름이 하나씩이다.
        Assert.IsEmpty(FindInScene<Unity.Netcode.NetworkManager>(), "NetworkManager");
        Assert.IsEmpty(FindInScene<SteamBootstrap>(), "SteamBootstrap");
        Assert.IsEmpty(FindInScene<SteamLobby>(), "SteamLobby");
        Assert.IsEmpty(FindInScene<InGameSceneFlow>(), "InGameSceneFlow");
        Assert.IsEmpty(FindInScene<UIManager>(), "UIManager");
        Assert.IsEmpty(FindInScene<UnityEngine.EventSystems.EventSystem>(), "EventSystem");
    }

    [Test]
    public void Scene_HasNoInScenePlacedNetworkObjects()
    {
        // S-702: 동기화는 이름 있는 메시지로 하므로 인게임 씬에 NetworkObject를 두지 않는다. 두면 호스트가 씬을 먼저 내리며
        // 디스폰을 보내, 게스트에서 그 오브젝트만 씬보다 먼저 파괴되어 카메라·라벨이 파괴된 플레이어를 본다(2PC에서 발견).
        Assert.IsEmpty(FindInScene<Unity.Netcode.NetworkObject>().Select(networkObject => networkObject.name));
    }

    [Test]
    public void Spawner_UsesCoopControllerAsStageClock()
    {
        // S-402: 장애물 생성 시각·위치를 전진과 같은 시계로 계산해 두 PC가 같은 위치에 만든다.
        ObstacleSpawner spawner = FindInScene<ObstacleSpawner>().Single();

        Assert.AreSame(FindInScene<CoopController>().Single(), GetField<CoopController>(spawner, "stageClock"));
    }

    [TestCase("centerLaneX")]
    [TestCase("laneSpacing")]
    public void Spawner_UsesSameRailGeometryAsCoopController(string field)
    {
        // 레일 위치는 두 컴포넌트에 따로 저장된다. 다르면 장애물과 플레이어가 서로 다른 X에 선다.
        ObstacleSpawner spawner = FindInScene<ObstacleSpawner>().Single();
        CoopController coop = FindInScene<CoopController>().Single();

        Assert.AreEqual(GetField<float>(coop, field), GetField<float>(spawner, field));
    }

    [TestCase("cycleIntervalSeconds", 1.5f)]
    [TestCase("spawnDistance", 20f)]
    public void Spawner_SceneAndScriptDefault_UseDecidedObstacleTiming(string field, float expected)
    {
        // D-028: 장애물 사이클 간격 1.5초, 생성 거리 20. 씬 값과 새로 붙인 스포너의 기본값이 같은 값을 쓴다.
        ObstacleSpawner sceneSpawner = FindInScene<ObstacleSpawner>().Single();
        var defaultObject = new GameObject("DefaultObstacleSpawner");
        try
        {
            ObstacleSpawner defaultSpawner = defaultObject.AddComponent<ObstacleSpawner>();

            Assert.AreEqual(expected, GetField<float>(sceneSpawner, field), "씬 값");
            Assert.AreEqual(expected, GetField<float>(defaultSpawner, field), "스크립트 기본값");
        }
        finally
        {
            Object.DestroyImmediate(defaultObject);
        }
    }

    /// <summary>URP Lit의 기본 색(_BaseMap × _BaseColor)을 uv에서 읽는다. 텍스처는 가져오기 설정과 관계없이 원본 파일에서 읽는다.</summary>
    private static Color SampleBaseColor(Material material, Vector2 uv)
    {
        Texture baseMap = material.GetTexture("_BaseMap");
        Assert.IsNotNull(baseMap, $"{material.name}의 _BaseMap");

        var texture = new Texture2D(2, 2);
        try
        {
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(baseMap))));
            texture.filterMode = FilterMode.Point;
            texture.wrapMode = TextureWrapMode.Repeat;
            return texture.GetPixelBilinear(uv.x, uv.y) * material.GetColor("_BaseColor");
        }
        finally
        {
            Object.DestroyImmediate(texture);
        }
    }

    private static void AssertColor(Color expected, Color actual, string message)
    {
        Assert.AreEqual(expected.r, actual.r, COLOR_TOLERANCE, message + " R");
        Assert.AreEqual(expected.g, actual.g, COLOR_TOLERANCE, message + " G");
        Assert.AreEqual(expected.b, actual.b, COLOR_TOLERANCE, message + " B");
    }
}
