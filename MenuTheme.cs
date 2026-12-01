using UnityEngine;

public sealed partial class ModMenuOverlay
{
    private enum MenuTab { Game, Levels, Fun, Skins, Progress }

    private static readonly string[] MenuTabs = { "Gameplay", "Levels", "Fun Mods", "Skins", "Unlocks" };
    private static readonly Color TextColor = new Color32(239, 234, 250, 255);
    private static readonly Color MutedText = new Color32(185, 176, 202, 255);

    private MenuTab menuTab;
    private MenuTab requestedTab;
    private Vector2 panelPosition = new Vector2(16, 64);
    private Vector2 dragOffset;
    private int dragControl;
    private Vector2 progressScroll;
    private GUISkin menuSkin;
    private GUIStyle menuTitle;
    private GUIStyle menuNavigation;
    private GUIStyle closeButton;
    private Texture2D panelFill;
    private Texture2D panelBorder;
    private Texture2D panelAccent;

    private void EnsureMenuTheme()
    {
        if (menuSkin != null)
            return;

        menuSkin = Instantiate(GUI.skin);
        panelFill = SolidTexture(new Color32(24, 21, 33, 255));
        panelBorder = SolidTexture(new Color32(62, 53, 78, 255));
        panelAccent = SolidTexture(new Color32(164, 119, 252, 255));
        var control = SolidTexture(new Color32(40, 35, 54, 255));
        var hover = SolidTexture(new Color32(55, 45, 75, 255));
        var selected = SolidTexture(new Color32(86, 54, 137, 255));
        var selectedHover = SolidTexture(new Color32(111, 73, 171, 255));

        menuSkin.button = MakeControl(menuSkin.button, control, hover, selected, selectedHover);
        menuSkin.toggle = new GUIStyle(menuSkin.toggle)
        {
            fontSize = 14,
            fixedHeight = 28,
            normal = { textColor = TextColor },
            onNormal = { textColor = TextColor },
            hover = { textColor = TextColor },
            onHover = { textColor = TextColor }
        };
        menuSkin.label = new GUIStyle(menuSkin.label)
        {
            fontSize = 13,
            wordWrap = true,
            normal = { textColor = MutedText }
        };
        menuSkin.box = new GUIStyle(menuSkin.box)
        {
            border = new RectOffset(),
            alignment = TextAnchor.MiddleCenter,
            normal = { background = panelFill, textColor = TextColor }
        };
        menuTitle = new GUIStyle(menuSkin.label)
        {
            fontSize = 23,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = TextColor }
        };
        menuNavigation = new GUIStyle(menuSkin.button)
        {
            fontSize = 12,
            padding = new RectOffset(2, 2, 0, 0)
        };
        closeButton = new GUIStyle(menuNavigation) { fixedHeight = 0 };
    }

    private static GUIStyle MakeControl(GUIStyle template, Texture2D normal, Texture2D hover,
        Texture2D selected, Texture2D selectedHover)
    {
        var style = new GUIStyle(template)
        {
            border = new RectOffset(),
            margin = new RectOffset(2, 2, 3, 3),
            padding = new RectOffset(8, 8, 0, 0),
            alignment = TextAnchor.MiddleCenter,
            fontSize = 14,
            fixedHeight = 30
        };
        style.normal.background = normal;
        style.hover.background = hover;
        style.active.background = selectedHover;
        style.focused.background = hover;
        style.onNormal.background = selected;
        style.onHover.background = selectedHover;
        style.onActive.background = selectedHover;
        style.onFocused.background = selected;
        foreach (var state in new[] { style.normal, style.hover, style.active, style.focused,
            style.onNormal, style.onHover, style.onActive, style.onFocused })
            state.textColor = TextColor;
        return style;
    }

    private static Texture2D SolidTexture(Color color)
    {
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.SetPixel(0, 0, color);
        texture.Apply(false, true);
        return texture;
    }

    private void DrawMenuPanel()
    {
        float width = Mathf.Min(480f, Screen.width - 16f);
        float height = Mathf.Min(480f, Screen.height - 16f);
        if (width < 250f || height < 165f)
            return;

        panelPosition = ClampPanelPosition(panelPosition, width, height);
        var dragArea = new Rect(panelPosition.x, panelPosition.y, width - 94, 74);
        HandleMenuDrag(dragArea, width, height);
        var panel = new Rect(panelPosition.x, panelPosition.y, width, height);
        GUI.DrawTexture(panel, panelBorder);
        GUI.DrawTexture(new Rect(panel.x + 1, panel.y + 1, width - 2, height - 2), panelFill);
        GUI.DrawTexture(new Rect(panel.x + 1, panel.y + 1, width - 2, 3), panelAccent);
        GUI.Label(new Rect(panel.x + 16, panel.y + 4, width - 112, 30), "Cruseland ModMenu", menuTitle);
        GUI.Label(new Rect(panel.x + 16, panel.y + 32, width - 32, 20), "hyposelenia completed it with codex <3");
        GUI.Label(new Rect(panel.x + 16, panel.y + 52, width - 32, 20), "Drag here to move");
        if (GUI.Button(new Rect(panel.xMax - 90, panel.y + 13, 76, 28), "Close (F8)", closeButton))
        {
            menuVisible = false;
            ReleaseMenuDrag();
        }

        // Change GUILayout trees only on Layout, before Unity replays their controls.
        if (Event.current.type == EventType.Layout && requestedTab != menuTab)
        {
            menuTab = requestedTab;
            if (menuTab == MenuTab.Skins)
            {
                builtInSkins = SkinsBase.Cargar();
                customSkins = SkinsPersonalizadas.Todas();
            }
        }
        var nav = new Rect(panel.x + 14, panel.y + 78, width - 28, 30);
        requestedTab = (MenuTab)GUI.Toolbar(nav, (int)requestedTab, MenuTabs, menuNavigation);

        GUILayout.BeginArea(new Rect(panel.x + 14, panel.y + 119, width - 28, height - 133));
        switch (menuTab)
        {
            case MenuTab.Levels: DrawLevelSelector(); break;
            case MenuTab.Fun: DrawFunMods(); break;
            case MenuTab.Skins: DrawSkinChanger(); break;
            case MenuTab.Progress: DrawProgress(); break;
            default: DrawMenu(); break;
        }
        GUILayout.EndArea();
    }

    private void HandleMenuDrag(Rect dragArea, float width, float height)
    {
        int control = GUIUtility.GetControlID("CursedlandMenuDrag".GetHashCode(), FocusType.Passive);
        var input = Event.current;
        switch (input.GetTypeForControl(control))
        {
            case EventType.MouseDown when input.button == 0 && dragArea.Contains(input.mousePosition):
                dragControl = control;
                GUIUtility.hotControl = control;
                dragOffset = input.mousePosition - panelPosition;
                input.Use();
                break;
            case EventType.MouseDrag when dragControl == control && GUIUtility.hotControl == control:
                panelPosition = ClampPanelPosition(input.mousePosition - dragOffset, width, height);
                input.Use();
                break;
            case EventType.MouseUp when input.button == 0 && dragControl == control:
                ReleaseMenuDrag();
                input.Use();
                break;
        }
    }

    private void ReleaseMenuDrag()
    {
        if (dragControl != 0 && GUIUtility.hotControl == dragControl)
            GUIUtility.hotControl = 0;
        dragControl = 0;
    }

    private static Vector2 ClampPanelPosition(Vector2 position, float width, float height)
    {
        return new Vector2(Mathf.Clamp(position.x, 8, Screen.width - width - 8),
            Mathf.Clamp(position.y, 8, Screen.height - height - 8));
    }
}
