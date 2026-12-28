// 菜单、准星和改枪面板共用的画图工具。这里只负责画，不改变游戏状态。
using UnityEngine;

internal static class GameUI
{
    // 把白色贴图染色再拉伸为矩形。用完恢复颜色，避免后面绘制的文字也变色。
    public static void Bar(float x, float y, float width, float height, Color color)
    {
        var previous = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        GUI.color = previous;
    }

    // 从当前皮肤复制一份文字样式，修改它不会改变其他标签。
    public static GUIStyle Bold(int size, TextAnchor alignment = TextAnchor.MiddleLeft)
        => new GUIStyle(GUI.skin.label)
        {
            alignment = alignment, fontSize = size, fontStyle = FontStyle.Bold
        };

    // 保存和恢复 GUI.matrix 由调用者负责。原点改变后，面板内部坐标可以保持不变。
    public static void SetOrigin(float x, float y, float scale)
        => GUI.matrix = Matrix4x4.TRS(new Vector3(x, y, 0), Quaternion.identity, Vector3.one * scale);
}
