using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Запуск вручну у Play Mode після вибору потрібного стану HUD, без роботи кожен кадр.
public static class RtsUiOverflowAudit
{
    private const float Tolerance = 2f;
    private const int ReportLimit = 30;

    [MenuItem("Tools/RTS/UI/Audit Visible Text And Icons")]
    public static void Audit()
    {
        Canvas.ForceUpdateCanvases();
        int textCount = 0, iconCount = 0, issues = 0;
        var corners = new Vector3[4];

        foreach (TextMeshProUGUI text in Object.FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Exclude))
        {
            Canvas canvas = text.canvas;
            if (!text.isActiveAndEnabled || canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace ||
                string.IsNullOrWhiteSpace(text.text) || text.canvasRenderer.cull || text.canvasRenderer.GetInheritedAlpha() < 0.01f)
                continue;

            textCount++;
            text.ForceMeshUpdate();
            Rect rect = text.rectTransform.rect;
            TMP_TextInfo info = text.textInfo;
            bool glyphOutside = false;
            for (int i = 0; i < info.characterCount; i++)
            {
                TMP_CharacterInfo ch = info.characterInfo[i];
                if (!ch.isVisible)
                    continue;
                if (!Contains(rect, ch.bottomLeft) || !Contains(rect, ch.topRight))
                {
                    glyphOutside = true;
                    break;
                }
            }

            bool offCanvas = !InsideParent(text.rectTransform, canvas.rootCanvas.transform as RectTransform, corners) &&
                             !HasMask(text.transform);
            if (glyphOutside || text.isTextOverflowing || text.isTextTruncated || offCanvas)
            {
                string reason = $"glyph outside={glyphOutside}, overflow={text.isTextOverflowing}, " +
                                $"truncated={text.isTextTruncated}, off canvas={offCanvas}";
                Report(text, reason, ref issues);
            }
        }

        foreach (Image image in Object.FindObjectsByType<Image>(FindObjectsInactive.Exclude))
        {
            Canvas canvas = image.canvas;
            if (!image.isActiveAndEnabled || canvas == null || canvas.rootCanvas.renderMode == RenderMode.WorldSpace ||
                image.canvasRenderer.cull || image.canvasRenderer.GetInheritedAlpha() < 0.01f || HasMask(image.transform) || image.color.a < 0.05f)
                continue;
            string name = image.name;
            bool isControl = image.GetComponent<Button>() != null || image.GetComponent<TMP_Dropdown>() != null ||
                             image.GetComponent<TMP_InputField>() != null;
            bool isIndicator = name.Contains("Icon") || name.Contains("Badge") || name.Contains("Progress");
            if (!isControl && !isIndicator)
                continue;

            iconCount++;
            RectTransform parent = image.rectTransform.parent as RectTransform;
            if (!InsideParent(image.rectTransform, parent, corners) ||
                !InsideParent(image.rectTransform, canvas.rootCanvas.transform as RectTransform, corners))
                Report(image, "control, icon, badge or progress rectangle exceeds parent/canvas (verify if intentional)", ref issues);
        }
        Debug.Log($"UI overflow audit: {textCount} visible text elements; {iconCount} controls/icons/badges/progress elements; " +
                  $"{issues} candidates. Printed first {Mathf.Min(issues, ReportLimit)}. Check other HUD states/resolutions separately.");
    }

    private static bool Contains(Rect rect, Vector3 point)
    {
        return point.x >= rect.xMin - Tolerance && point.x <= rect.xMax + Tolerance &&
               point.y >= rect.yMin - Tolerance && point.y <= rect.yMax + Tolerance;
    }

    private static bool InsideParent(RectTransform element, RectTransform parent, Vector3[] corners)
    {
        if (parent == null || parent == element)
            return true;
        element.GetWorldCorners(corners);
        for (int i = 0; i < corners.Length; i++)
            if (!Contains(parent.rect, parent.InverseTransformPoint(corners[i])))
                return false;
        return true;
    }

    private static bool HasMask(Transform child)
    {
        return child.GetComponentInParent<RectMask2D>() != null || child.GetComponentInParent<Mask>() != null;
    }

    private static void Report(Component component, string reason, ref int issues)
    {
        if (++issues > ReportLimit)
            return;
        var names = new List<string>();
        for (Transform current = component.transform; current != null; current = current.parent)
            names.Add(current.name);
        names.Reverse();
        Debug.LogWarning($"UI audit: {string.Join("/", names)}: {reason}", component);
    }
}
