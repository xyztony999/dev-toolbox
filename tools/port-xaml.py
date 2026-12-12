#!/usr/bin/env python3
"""WinUI3 XAML -> Avalonia AXAML 转换（XML 感知，linux-client F 阶段一次性移植工具）。

用 lxml 解析-变换-序列化（保留注释与格式），避免文本正则的标签配对问题。
确定性规则与上一版一致；结构规则（Grid 视觉属性 -> Border 包裹）在树上完成。
"""
import re
import sys
from pathlib import Path

from lxml import etree

SRC = Path("clients/windows/src/DevToolbox.App")
DST = Path("clients/linux/src/DevToolbox.App")

WINPRES = "http://schemas.microsoft.com/winfx/2006/xaml/presentation"
AVPRES = "https://github.com/avaloniaui"
WINX = "http://schemas.microsoft.com/winfx/2006/xaml"

RENAME = {
    "Page": "UserControl",
    "TabView": "TabControl",
    "TabViewItem": "TabItem",
    "ListView": "ListBox",
    "GridView": "ListBox",
    "ContentDialog": "Window",
    "InfoBar": "NoticeBar",
    "ProgressRing": "ProgressBar",
    "FontIcon": "PathIcon",
    "Frame": "ContentControl",   # Avalonia 无 Frame（NameGenerator 亦不为其生成字段）
}
DROP_PROPS = {"PaneDisplayMode", "IsItemClickEnabled", "CanUserReorder", "SingleSelectionFollowsFocus",
              "ShowsScrollIndicator", "TabWidthMode", "ItemContainerStyle", "SelectionMode"}
VISUAL = ("BorderBrush", "BorderThickness", "Padding", "CornerRadius", "Background")


def qn(ns, local):
    return f"{{{ns}}}{local}"


def convert_file(src: Path, dst: Path):
    parser = etree.XMLParser(remove_blank_text=False, resolve_entities=False)
    tree = etree.parse(str(src), parser)
    root = tree.getroot()

    # --- 1) 命名空间 ---
    nsmap = dict(root.nsmap or {})
    nsmap[None] = AVPRES
    nsmap["x"] = WINX  # Avalonia 的 x:Class 只认 WinFX URI（实测）
    # 预声明标准前缀：否则 lxml 序列化时给 clr-namespace 元素编 ns0/ns1 临时前缀，
    # Avalonia 的 NameGenerator 读到带内联 xmlns 的文件会静默跳过（实测不生成字段）。
    # 前缀必须带 assembly 限定：Core 程序集的类型在 App 程序集里解析不到
    # （实测 "Unable to resolve type X from namespace clr-namespace:..." 即缺 assembly）。
    nsmap["controls"] = "clr-namespace:DevToolbox.App.Controls;assembly=DevToolbox.App"
    nsmap["local"] = "clr-namespace:DevToolbox.App.Views;assembly=DevToolbox.App"
    nsmap["vm"] = "clr-namespace:DevToolbox.App.ViewModels;assembly=DevToolbox.App"
    nsmap["models"] = "clr-namespace:DevToolbox.Client.Core.Models;assembly=DevToolbox.Client.Core"
    for pfx, uri in list(nsmap.items()):
        if uri and uri.startswith("using:"):
            # Avalonia 用 clr-namespace: URI；丢掉别名会让 {StaticResource}/{Binding}
            # 里的前缀（models:/controls:）解析失败。
            nsmap[pfx] = "clr-namespace:" + uri[len("using:"):]
    # 0) 内联 ContentDialog 整块移除（页内对话框；code-behind 已改用独立 Window+ShowDialog）。
    #    必须在 RENAME（ContentDialog->Window）之前做，否则会产生嵌套 Window。
    for cd in root.iter(qn(WINPRES, "ContentDialog")):
        par = cd.getparent()
        if par is not None and par is not root:
            par.remove(cd)

    new_root = etree.Element(qn(AVPRES, RENAME.get(etree.QName(root).localname, etree.QName(root).localname)), nsmap={k: v for k, v in nsmap.items() if v})
    # 复制属性（跳过命名空间声明）
    for k, v in root.attrib.items():
        new_root.set(k, v)

    def walk(src_el, dst_el):
        # 元素重命名
        tag = etree.QName(src_el).localname if isinstance(src_el.tag, str) else None
        if tag is None:
            return
        target = etree.SubElement(dst_el, qn(AVPRES, RENAME.get(tag, tag)))
        for k, v in src_el.attrib.items():
            if k.startswith("{"):
                uri, local = k[1:].split("}", 1)
                name = qn(uri, local)          # 保留 x:/xaml 等前缀（NameGenerator 依赖）
            else:
                name = k
            local_name = name.split("}", 1)[1] if name.startswith("{") else name
            if local_name in DROP_PROPS:
                continue
            if local_name == "Visibility":
                target.set("IsVisible", v)
                continue
            target.set(name, v)
        # 值级替换：x:Bind→Binding / ThemeResource→DynamicResource / 函数绑定→Converter
        for k in list(target.attrib):
            v = target.attrib[k]
            v = v.replace("{ThemeResource ", "{DynamicResource ")
            if "{x:Bind" in v:
                v = re.sub(r"\{x:Bind\s+([^,}]+?)(?:,\s*Mode=\w+)?\}",
                           lambda m: "{Binding " + m.group(1).strip() + "}", v)
            # WinUI x:Bind 函数绑定 → Avalonia Converter（Ui 静态方法的 IValueConverter 承载）
            m = re.match(r"\{Binding local:Ui\.(\w+)\(([^)]*)\)\}", v)
            if m:
                fn, arg = m.group(1), m.group(2).strip()
                if fn in ("NotB", "Indeterminate"):
                    v = "{Binding !" + arg + "}"
                elif fn == "HasAny":
                    v = "{Binding " + arg.replace("VM.SelectedCandidateCount", "VM.HasCandidates") + "}"
                elif fn == "ToolNames":
                    v = "{x:Static local:Ui.ToolNames}"
                else:
                    v = "{Binding " + arg + ", Converter={x:Static local:UiConverters." + fn + "}}"
            target.attrib[k] = v
        for child in src_el:
            if isinstance(child.tag, str):
                walk(child, target)
            elif child.tag is etree.Comment:
                target.append(etree.Comment(child.text))
            elif child.tag is etree.PI:
                pass

    # 先建立根（处理根的属性与 xmlns:local 等）
    for k, v in root.attrib.items():
        new_root.set(k, v)
    for child in root:
        if isinstance(child.tag, str):
            walk(child, new_root)
        elif child.tag is etree.Comment:
            new_root.append(etree.Comment(child.text))

    # --- 2) 结构：Grid 视觉属性 -> Border 包裹 ---
    for grid in list(new_root.iter(qn(AVPRES, "Grid"))):
        vis = {k: v for k, v in grid.attrib.items() if k in VISUAL}
        if not vis:
            continue
        parent = grid.getparent()
        if parent is None:
            continue
        idx = parent.index(grid)
        for k in vis:
            del grid.attrib[k]
        border = etree.Element(qn(AVPRES, "Border"), {k: v for k, v in vis.items()})
        parent.remove(grid)
        border.append(grid)
        parent.insert(idx, border)

    # --- 3) 特殊承载 ---
    # 3a) 自定义控件/别名前缀：lxml 把前缀元素落进默认命名空间，Avalonia 解析不到。
    from lxml import etree as ET
    NSC = "clr-namespace:DevToolbox.App.Controls;assembly=DevToolbox.App"
    NSV = "clr-namespace:DevToolbox.App.ViewModels;assembly=DevToolbox.App"
    NSM = "clr-namespace:DevToolbox.Client.Core.Models;assembly=DevToolbox.Client.Core"
    CUSTOM = {
        "NoticeBar": NSC, "CardGrid": NSC, "RuntimeMark": NSC, "BrandMark": NSC,
        "ChangeTable": NSC, "KeygenPanelControl": NSC, "RemoteManagerControl": NSC,
    }
    ALIAS = {"controls": NSC, "local": "clr-namespace:DevToolbox.App.Views;assembly=DevToolbox.App",
             "vm": NSV, "models": NSM}
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        base = local.split(".", 1)[0]
        if base in CUSTOM:
            el.tag = qn(CUSTOM[base], local)
            continue
        m = re.match(r"(controls|local|vm|models):(.+)", local)
        if m and m.group(1) in ALIAS:
            el.tag = qn(ALIAS[m.group(1)], m.group(2))

    # 3a-2) WinUI 属性元素（ListView.ItemTemplate / Grid.RowDefinitions ...）：
    #       局部名带点前缀，RENAME 表命中不到——按点前基名再归一。
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES or "." not in local:
            continue
        base, rest = local.split(".", 1)
        if base in RENAME:
            el.tag = qn(AVPRES, RENAME[base] + "." + rest)

    # 3b) Style -> Classes；Header -> Watermark；ColumnSpacing/RowSpacing 去除；
    #     ScrollViewer.* 附加属性去除；残留 x:Bind 清空。
    for el in list(new_root.iter()):
        for k in list(el.attrib):
            v = el.attrib[k]
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            if lk == "Style" and (v.startswith("{DynamicResource ") or v.startswith("{StaticResource ")):
                del el.attrib[k]
                el.set("Classes", v.split(" ", 1)[1].rstrip("}"))
            elif lk == "Padding" and local == "StackPanel":
                del el.attrib[k]      # Avalonia StackPanel 无 Padding（子项 Margin 承担）
            elif lk in ("ColumnSpacing", "RowSpacing"):
                del el.attrib[k]      # Avalonia：StackPanel 用 Spacing；Grid 用 ColumnSpacing 直载属性
            elif lk.startswith("ScrollView."):
                del el.attrib[k]
            elif lk == "Header":
                del el.attrib[k]
                el.set("Watermark", v)
            elif "{x:Bind" in v:
                del el.attrib[k]      # 无参 x:Bind（如 Tag="{x:Bind}"）在本侧无意义
    # StackPanel 的 ColumnSpacing -> Spacing
    for el in list(new_root.iter(qn(AVPRES, "StackPanel"))):
        if el.get("ColumnSpacing") is not None:
            el.set("Spacing", el.get("ColumnSpacing"))
            del el.attrib["ColumnSpacing"]

    # 3c-0) WinUI 专有控件/属性的 Avalonia 等价
    CTRL_MAP = {
        "NumberBox": "NumericUpDown",
        "PasswordBox": "TextBox",
        "MenuFlyoutItem": "MenuItem",
        "MenuFlyout": "MenuFlyout",
        "AppBarButton": "Button",
    }
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri == AVPRES and local in CTRL_MAP:
            el.tag = qn(AVPRES, CTRL_MAP[local])
            if local == "PasswordBox":
                el.set("PasswordChar", "•")   # Avalonia TextBox 无 PasswordBox 密文形态
    # Watermark/PlaceholderText -> Watermark（Avalonia TextBox 用水印属性）
    for el in list(new_root.iter()):
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            if lk in ("PlaceholderText",):
                del el.attrib[k]
                el.set("Watermark", el.attrib.pop(k, "") or el.get("Watermark", ""))
    # IsClosable/IsOpen/Message/Severity（NoticeBar 的自定义属性）已随 controls 命名空间
    # 解析；Padding on NoticeBar 由控件自身承载。

    # 3b-2) ContentDialog -> Window 后的 WinUI 残余属性（Window 上不存在）
    DIALOG_LEFT = ("PrimaryButtonText", "CloseButtonText", "DefaultButton", "IsPrimaryButtonEnabled",
                   "IsSecondaryButtonEnabled", "DefaultButton", "TitleTemplate")
    for el in list(new_root.iter(qn(AVPRES, "Window"))):
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            if lk in DIALOG_LEFT:
                del el.attrib[k]

    # 3b-3) 按控件类型归一占位属性 + x:DataType 的程序集限定
    #   - Avalonia：TextBox.Watermark / ComboBox.PlaceholderText / NumericUpDown.Watermark
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            v = el.attrib[k]
            if lk == "PlaceholderText" and local in ("TextBox", "NumericUpDown"):
                del el.attrib[k]
                el.set("Watermark", v)
            if lk == "Watermark" and local == "ComboBox":
                del el.attrib[k]
                el.set("PlaceholderText", v)
            if lk == "x:DataType" or lk.endswith("}DataType"):
                # clr-namespace 需带程序集名，否则解析不到 Core 程序集里的类型
                nv = v.replace("clr-namespace:DevToolbox.Client.Core.Models",
                               "clr-namespace:DevToolbox.Client.Core.Models;assembly=DevToolbox.Client.Core")
                nv = nv.replace("clr-namespace:DevToolbox.App.ViewModels",
                               "clr-namespace:DevToolbox.App.ViewModels;assembly=DevToolbox.App")
                del el.attrib[k]
                el.set("DataType", nv)
    # WinUI 的 DisplayMemberPath：Avalonia ComboBox 用 DisplayMemberBinding/无此属性——移除
    for el in list(new_root.iter()):
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            if lk in ("DisplayMemberPath",):
                del el.attrib[k]

    # 3b-4) WinUI 专有属性的 Avalonia 归一（残留清扫）
    #   - TabItem.IsClosable/Watermark -> Header
    #   - StackPanel Padding（ converter 主规则外的嵌套情形）
    #   - 空 Color/Thickness 值（Avalonia 不接受无值资源）
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        if local == "TabItem":
            if el.get("Watermark") is not None and el.get("Header") is None:
                el.set("Header", el.get("Watermark"))
            for k in ("Watermark", "IsClosable"):
                if k in el.attrib:
                    del el.attrib[k]
        if local == "StackPanel":
            for k in list(el.attrib):
                lk2 = k.split("}", 1)[1] if k.startswith("{") else k
                if lk2 in ("Padding", "BorderBrush", "BorderThickness", "CornerRadius", "Background"):
                    del el.attrib[k]   # Avalonia StackPanel 无这些视觉属性
        if local in ("Color", "Thickness", "CornerRadius") and (el.text or "").strip() == "":
            # 空值资源：Avalonia 需要显式默认值
            el.text = {"Color": "#00000000", "Thickness": "0", "CornerRadius": "0"}[local]

    # 3b-5) x:DataType 的程序集限定（clr-namespace 不带 assembly 解析不到 Core 程序集类型）
    for el in list(new_root.iter()):
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            if lk == "DataType":
                v = el.attrib[k]
                nv = v
                if "assembly=" not in nv:
                    if "DevToolbox.Client.Core" in nv:
                        nv += ";assembly=DevToolbox.Client.Core"
                    elif "DevToolbox.App" in nv:
                        nv += ";assembly=DevToolbox.App"
                if nv != v:
                    del el.attrib[k]
                    el.set(qn(WINX, "DataType"), nv)   # 保留 x: 前缀（Avalonia 要求）
    # WinUI 的 ToolTipService.ToolTip 附加属性 -> ToolTip（Avalonia 直载）
    for el in list(new_root.iter()):
        for k in list(el.attrib):
            if k.endswith("}ToolTipService.ToolTip"):
                v = el.attrib.pop(k)
                el.set("ToolTip", v)

    # 3b-6) 视觉/属性末段清扫
    #   - Path 的 StrokeStartLineCap/StrokeEndLineCap -> StrokeLineCap
    #   - PathIcon 的 Text -> Data（WinUI FontIcon 的 Glyph 转 Data 场景）
    #   - TabControl.TabItems -> Items（Avalonia TabControl 用 Items）
    #   - ToggleSwitch 的 IsOn -> IsChecked
    #   - ContentDialog 残余的 Title/DefaultButton 已在 Window 上剥离
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            v = el.attrib[k]
            if lk in ("StrokeStartLineCap", "StrokeEndLineCap"):
                del el.attrib[k]
                el.set("StrokeLineCap", v)
            elif lk == "Text" and local == "PathIcon":
                del el.attrib[k]
                el.set("Data", v)
            elif lk == "TabItems":
                del el.attrib[k]
                # 属性元素形式 <TabControl.TabItems> 由结构规则处理
            elif lk == "IsOn" and local == "ToggleSwitch":
                del el.attrib[k]
                el.set("IsChecked", v)
            elif lk == "OnContent" or lk == "OffContent":
                del el.attrib[k]

    # 3b-7) 末段清扫二
    #   - TabControl.TabItems 属性元素 -> Items（已在 RENAME 处理点前缀）
    #   - IsAddTabButtonVisible / UseSystemFocusVisuals / AcceptsReturn（PathIcon.Text）等
    #     WinUI 专有属性直接移除
    #   - Text 落在 PathIcon/Path 上时转 Data
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            v = el.attrib[k]
            if lk == "Text" and local in ("MenuItem", "TabItem"):
                del el.attrib[k]
                el.set("Header", v)
            if lk in ("IsAddTabButtonVisible", "UseSystemFocusVisuals", "AcceptsReturn",
                       "IsSpellCheckEnabled", "TextReadingOrder", "AllowDrop",
                       "IsTextScaleFactorEnabled", "XYFocusDown", "KeyboardAcceleratorPlacementMode"):
                del el.attrib[k]
            elif lk == "Text" and local in ("PathIcon", "Path"):
                del el.attrib[k]
                el.set("Data", v)
            elif lk == "Watermark" and local not in ("TextBox", "NumericUpDown", "AutoCompleteBox"):
                del el.attrib[k]
                el.set("ToolTip", v) if local != "MenuItem" else None
            elif lk == "ToolTip" and local in ("Border", "Grid", "StackPanel"):
                del el.attrib[k]

    # 2b) 内联 ContentDialog（页内对话框）：Avalonia Window 是 TopLevel 不能作子元素。
    #     这类对话框在 code-behind 已改为独立 Window（ShowDialog），整块移除。
    for cd in list(new_root.iter(qn(AVPRES, "ContentDialog"))):
        parent = cd.getparent()
        if parent is not None and parent is not new_root:
            parent.remove(cd)

    # 2c) 函数绑定所在文件自动注册转换器资源
    needs_res = any("UiConverters." in v
                    for el in new_root.iter() if isinstance(el.tag, str)
                    for v in el.attrib.values())
    if needs_res and new_root.find(qn(AVPRES, "UserControl.Resources")) is None:
        res = etree.Element(qn(AVPRES, "UserControl.Resources"))
        for name in ["UiLocalTime", "UiRequirementStatus", "UiPackageState",
                     "UiPackageStateBrush", "UiAvailabilityText", "UiDigest12",
                     "UiToolAvailableText", "UiToolAvailableBrush",
                     "UiStatusBrush", "UiAccentBrush"]:
            c = etree.Element(qn("clr-namespace:DevToolbox.App.Views;assembly=DevToolbox.App", name + "Converter"))
            c.set(qn(WINX, "Key"), name)
            res.append(c)
        new_root.insert(1, res)

    # 3c-0) WinUI 的 Style x:Key + TargetType -> Avalonia Selector（TargetType 属性不存在）
    for style in list(new_root.iter(qn(AVPRES, "Style"))):
        tt = style.get("TargetType")
        key = style.get(qn(WINX, "Key"))
        if tt and style.get("Selector") is None:
            style.attrib.pop("TargetType", None)
            base_t = tt.split(":", 1)[1] if ":" in tt else tt
            style.set("Selector", f"{base_t}.{key}" if key else base_t)
            # 保留 x:Key：ResourceDictionary 内的资源必须带键（Avalonia AVLN3000）

    # 3b-8) 末段清扫三
    #   - TabControl.TabItems 属性元素 -> Items（结构层）
    #   - ToggleSwitch.ToolTip -> 无该属性，删
    #   - TextBox.Password -> PasswordChar + 文本绑定（Avalonia 无 Password 属性）
    #   - Setter UseSystemFocusVisuals（WinUI 专有）-> 删
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        if local.endswith(".TabItems"):
            el.tag = qn(AVPRES, local.split(".", 1)[0] + ".Items")
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            v = el.attrib[k]
            if lk == "ToolTip" and local == "ToggleSwitch":
                del el.attrib[k]
            elif lk == "Password" and local == "TextBox":
                del el.attrib[k]
                el.set("PasswordChar", "•")
            elif lk == "UseSystemFocusVisuals":
                del el.attrib[k]
        if local == "Setter" and el.get("Property") == "UseSystemFocusVisuals":
            el.getparent().remove(el)

    # 3b-9) NumberBox 专有（SpinButtonPlacementMode/Increment/Value 等）与 MenuFlyoutSeparator
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        if local == "MenuFlyoutSeparator":
            el.tag = qn(AVPRES, "Separator")
        if local in ("NumericUpDown", "NumberBox"):
            for k in list(el.attrib):
                lk = k.split("}", 1)[1] if k.startswith("{") else k
                if lk in ("SpinButtonPlacementMode", "Increment", "Minimum", "Maximum",
                           "ValidationButton", "Value", "Text"):
                    if lk in ("Increment", "Minimum", "Maximum", "Value"):
                        el.set({"Increment": "Increment", "Minimum": "Minimum",
                                "Maximum": "Maximum", "Value": "Value"}[lk], el.attrib[k])
                    del el.attrib[k]

    # 3b-10) 末段清扫四：ListBox.ItemClick（Avalonia 无此事件）；PathIcon.Glyph
    #         （Avalonia PathIcon 用 Data）；ComboBox.SelectedValuePath（WinUI 专有）
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri != AVPRES:
            continue
        for k in list(el.attrib):
            lk = k.split("}", 1)[1] if k.startswith("{") else k
            v = el.attrib[k]
            if lk in ("ContentOrientation",):
                del el.attrib[k]   # Avalonia 无 ScrollViewer.ContentOrientation
            if lk == "IsEditable" and local == "ComboBox":
                del el.attrib[k]   # Avalonia ComboBox 无 IsEditable
            if lk == "ToolTipService.ToolTip":
                del el.attrib[k]   # Avalonia 无 ToolTipService 附加属性
            if lk == "ToolTip" and local in ("Border", "Grid", "StackPanel", "ScrollViewer"):
                del el.attrib[k]   # Avalonia 这些容器无 ToolTip（ToolTip 只面向 Control）
            if lk == "Expanding" and local == "Expander":
                del el.attrib[k]   # Avalonia Expander.Expanding 带 CancelRoutedEventArgs，签名不兼容
            if lk == "ItemClick":
                del el.attrib[k]        # 点击语义由 SelectionChanged 承担（D4 §0 A-1）
            elif lk == "Glyph":
                del el.attrib[k]
                if el.get("Data") is None:
                    el.set("Data", "M4,10 L12,10 M10,6 L14,10 L10,14")  # 等等宽几何占位
            elif lk in ("SelectedValuePath", "SelectedValue", "DisplayMemberPath"):
                if lk == "SelectedValue":
                    el.set("SelectedItem", v)
                del el.attrib[k]

    # 3c) 无 TargetType/Selector 的 Style：WinUI 依赖 Style.TargetType，Avalonia 编译期
    #     报 "Could not determine target type"——移除整个空 Style（视觉由主题资源承担）。
    for style in list(new_root.iter(qn(AVPRES, "Style"))):
        if style.get("TargetType") is None and style.get("Selector") is None:
            style.getparent().remove(style)

    # 3d) 拼写错元素 ScrollView -> ScrollViewer
    for el in list(new_root.iter()):
        if isinstance(el.tag, str) and el.tag.endswith("}ScrollView"):
            el.tag = qn(AVPRES, "ScrollViewer")

    #     把 controls/local/vm/models 前缀的引用迁到 clr-namespace:{对应程序集}。
    from lxml import etree as ET
    alias = {
        "controls": "clr-namespace:DevToolbox.App.Controls",
        "local": "clr-namespace:DevToolbox.App.Views",
        "vm": "clr-namespace:DevToolbox.App.ViewModels",
        "models": "clr-namespace:DevToolbox.Client.Core.Models",
    }
    for el in list(new_root.iter()):
        if not isinstance(el.tag, str):
            continue
        uri, local = el.tag[1:].split("}", 1)
        if uri == AVPRES:
            m = re.match(r"(controls|local|vm|models):(.+)", local)
            if m and m.group(1) in alias:
                el.tag = qn(alias[m.group(1)], m.group(2))


    # InfoBar 等价控件迁到 controls 命名空间（无前缀时 NameGenerator 不生成 x:Name 字段）
    for el in list(new_root.iter(qn(AVPRES, "NoticeBar"))):
        el.tag = qn(AVPRES, "NoticeBar")
    for el in new_root.iter():
        local = etree.QName(el).localname if isinstance(el.tag, str) else ""
        if local == "ProgressBar" and el.get("IsIndeterminate") is None:
            el.set("IsIndeterminate", "True")

    # 3e) 收尾：把所有 clr-namespace 元素归到已声明前缀（controls/local/vm/models），
    #     避免 lxml 编 ns0/ns1 内联 xmlns —— Avalonia NameGenerator 读到内联
    #     命名空间声明的文件会静默跳过（实测：该文件不生成 InitializeComponent）。
    from lxml import etree as ET2
    pref_by_ns = {
        "clr-namespace:DevToolbox.App.Controls;assembly=DevToolbox.App": "controls",
        "clr-namespace:DevToolbox.App.Views;assembly=DevToolbox.App": "local",
        "clr-namespace:DevToolbox.App.ViewModels;assembly=DevToolbox.App": "vm",
        "clr-namespace:DevToolbox.Client.Core.Models;assembly=DevToolbox.Client.Core": "models",
    }
    for el in new_root.iter():
        if not isinstance(el.tag, str):
            continue
        uri = el.tag[1:].split("}", 1)[0]
        if uri in pref_by_ns:
            localname = el.tag[1:].split("}", 1)[1]
            # 用 QName 前綴形式重设 tag：lxml 会优先用 nsmap 里已声明的前缀
            el.tag = ET2.QName("{" + uri + "}", localname).text if False else el.tag
    # lxml 序列化时按 nsmap 优先：清理元素上的内联 xmlns 声明（nsmap 已有）
    for el in new_root.iter():
        for k in list(el.attrib):
            if k.startswith("xmlns"):
                del el.attrib[k]

    tree = etree.ElementTree(new_root)
    dst.parent.mkdir(parents=True, exist_ok=True)
    tree.write(str(dst), encoding="utf-8", xml_declaration=True, pretty_print=True)


HANDWRITTEN = {"App.axaml", "NoticeBar.axaml", "ConfirmWindow.axaml",
               "ThemeResources.axaml", "RegisterDialog.axaml", "ProfileEditorDialog.axaml"}


def main() -> int:
    n = 0
    for src in sorted(SRC.rglob("*.xaml")):
        if any(p in src.parts for p in ("obj", "bin")):
            continue
        rel = src.relative_to(SRC)
        if rel.with_suffix(".axaml").name in HANDWRITTEN:
            continue
        rel = src.relative_to(SRC)
        convert_file(src, DST / rel.with_suffix(".axaml"))
        n += 1
    print(f"converted {n} xaml -> axaml (well-formed guaranteed by lxml)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
