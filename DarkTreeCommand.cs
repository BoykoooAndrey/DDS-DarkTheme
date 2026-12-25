using System;
using System.Diagnostics;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using ICSharpCode.Core;

namespace DdsDarkTheme
{
    public class DarkTreeCommand : AbstractCommand
    {
        private static Timer timer;
        private static readonly Color BackgroundColor = Color.FromArgb(30, 30, 30);
        private static readonly Color TextColor = Color.FromArgb(212, 212, 212);
        private static readonly Color SecondaryTextColor = Color.FromArgb(150, 150, 150);
        private static bool shellDiagnosticsWritten;
        private static bool shellErrorWritten;
        private static readonly Stopwatch UiDumpClock = Stopwatch.StartNew();
        private static bool uiDumpWritten;
        private static readonly string LogPath = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "DdsDarkTheme-shell.log");

        public override void Run()
        {
            if (timer != null)
                return;
            timer = new Timer();
            timer.Interval = 2000;
            timer.Tick += OnTimerTick;
            timer.Start();
        }

        private static void OnTimerTick(object sender, EventArgs e)
        {
            try
            {
                ApplyShellTheme();
            }
            catch (Exception ex)
            {
                LogShellError(ex);
            }

            try
            {
                ApplyBottomPanelsTheme();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DdsDarkTheme bottom panels: " + ex);
            }

            try
            {
                var tree = FindSolutionTree();
                if (tree != null && !tree.IsDisposed)
                    ApplyTheme(tree);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DdsDarkTheme tree: " + ex);
            }
        }

        private static TreeView FindSolutionTree()
        {
            Assembly studioAssembly = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == "Sungero.DevelopmentStudio")
                {
                    studioAssembly = assembly;
                    break;
                }
            }
            if (studioAssembly == null)
                return null;
            var padType = studioAssembly.GetType("Sungero.DevelopmentStudio.Pads.EntityTreePad");
            if (padType == null)
                return null;
            var instanceProperty = padType.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            if (instanceProperty == null)
                return null;
            var pad = instanceProperty.GetValue(null, null);
            if (pad == null)
                return null;
            var controlProperty = padType.GetProperty("Control", BindingFlags.Public | BindingFlags.Instance);
            if (controlProperty == null)
                return null;
            var rootControl = controlProperty.GetValue(pad, null) as Control;
            if (rootControl == null || rootControl.IsDisposed)
                return null;
            return FindTreeRecursively(rootControl);
        }

        private static TreeView FindTreeRecursively(Control parent)
        {
            var tree = parent as TreeView;
            if (tree != null && tree.Name == "EntityTree")
                return tree;
            foreach (Control child in parent.Controls)
            {
                var result = FindTreeRecursively(child);
                if (result != null)
                    return result;
            }
            return null;
        }

        private static void ApplyTheme(TreeView tree)
        {
            RegisterSolutionTreeDrawing(tree);
            if (tree.BackColor.ToArgb() != BackgroundColor.ToArgb())
                tree.BackColor = BackgroundColor;
            if (tree.ForeColor.ToArgb() != TextColor.ToArgb())
                tree.ForeColor = TextColor;
            tree.BeginUpdate();
            try
            {
                ApplyNodeColors(tree.Nodes);
            }
            finally
            {
                tree.EndUpdate();
            }
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TreeView, object>
            ObservedSolutionTrees = new System.Runtime.CompilerServices.ConditionalWeakTable<TreeView, object>();

        private static void RegisterSolutionTreeDrawing(TreeView tree)
        {
            object marker;
            if (ObservedSolutionTrees.TryGetValue(tree, out marker))
                return;
            ObservedSolutionTrees.Add(tree, new object());
            tree.DrawNode += DrawSolutionTreeNode;
            tree.GotFocus += SolutionTreeFocusChanged;
            tree.LostFocus += SolutionTreeFocusChanged;
            tree.AfterSelect += SolutionTreeAfterSelect;
            tree.DrawMode = TreeViewDrawMode.OwnerDrawText;
            tree.Invalidate();
        }

        private static void SolutionTreeFocusChanged(object sender, EventArgs e)
        {
            var tree = sender as TreeView;
            if (tree != null && !tree.IsDisposed)
                tree.Invalidate();
        }

        private static void SolutionTreeAfterSelect(object sender, TreeViewEventArgs e)
        {
            var tree = sender as TreeView;
            if (tree != null && !tree.IsDisposed)
                tree.Invalidate();
        }

        private static void DrawSolutionTreeNode(object sender, DrawTreeNodeEventArgs e)
        {
            var tree = sender as TreeView;
            if (tree == null || e.Node == null || e.Node != tree.SelectedNode ||
                e.Bounds.Width <= 0 || e.Bounds.Height <= 0)
            {
                // Значки, ветви и обычные подписи рисуются штатно.
                e.DrawDefault = true;
                return;
            }
            Color selectedBackground = tree.ContainsFocus
                ? Color.FromArgb(38, 79, 120)
                : Color.FromArgb(70, 70, 70);
            using (var brush = new SolidBrush(selectedBackground))
                e.Graphics.FillRectangle(brush, e.Bounds);
            var font = e.Node.NodeFont ?? tree.Font;
            TextRenderer.DrawText(e.Graphics, e.Node.Text, font, e.Bounds, Color.White,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            e.DrawDefault = false;
        }

        private static void ApplyNodeColors(TreeNodeCollection nodes)
        {
            foreach (TreeNode node in nodes)
            {
                var currentColor = node.ForeColor;
                if (currentColor.ToArgb() == Color.Black.ToArgb())
                    node.ForeColor = TextColor;
                else if (currentColor.ToArgb() == Color.Gray.ToArgb())
                    node.ForeColor = SecondaryTextColor;
                if (node.Nodes.Count > 0)
                    ApplyNodeColors(node.Nodes);
            }
        }

        // Не создаём панели принудительно: применяем тему только к тем,
        // которые DDS уже открыла самостоятельно.
        private static void ApplyBottomPanelsTheme()
        {
            Assembly sharpDevelop = null;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name == "ICSharpCode.SharpDevelop")
                {
                    sharpDevelop = assembly;
                    break;
                }
            }
            if (sharpDevelop == null)
                return;

            ThemePadIfCreated(sharpDevelop, "ICSharpCode.SharpDevelop.Gui.CompilerMessageView");
            ThemePadIfCreated(sharpDevelop, "ICSharpCode.SharpDevelop.Gui.ErrorListPad");
        }

        private static void ThemePadIfCreated(Assembly assembly, string typeName)
        {
            var type = assembly.GetType(typeName);
            if (type == null)
                return;
            var instanceField = type.GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
            if (instanceField == null)
                return;
            var instance = instanceField.GetValue(null);
            if (instance == null)
                return;
            var controlProperty = type.GetProperty("Control", BindingFlags.Public | BindingFlags.Instance);
            if (controlProperty == null)
                return;
            var root = controlProperty.GetValue(instance, null) as Control;
            if (root == null || root.IsDisposed)
                return;
            ThemeBottomControl(root);
        }

        private static void ThemeBottomControl(Control control)
        {
            if (control.IsDisposed)
                return;
            var strip = control as ToolStrip;
            if (strip != null)
            {
                ThemeBottomToolStrip(strip);
                return;
            }

            var list = control as ListView;
            if (list != null && control.GetType().FullName == "ICSharpCode.SharpDevelop.Gui.TaskView")
                ThemeErrorList(list);

            if (control is Panel || control is RichTextBox || control is ListView)
            {
                if (control.BackColor.ToArgb() != BackgroundColor.ToArgb())
                    control.BackColor = BackgroundColor;
                if (control.ForeColor.ToArgb() != TextColor.ToArgb())
                    control.ForeColor = TextColor;
            }
            foreach (Control child in control.Controls)
                ThemeBottomControl(child);
        }

        private static readonly System.Collections.Generic.HashSet<ListView> ThemedErrorLists =
            new System.Collections.Generic.HashSet<ListView>();

        private static void ThemeErrorList(ListView list)
        {
            if (list.GridLines)
                list.GridLines = false;
            if (ThemedErrorLists.Contains(list))
                return;
            ThemedErrorLists.Add(list);
            list.DrawColumnHeader += DrawErrorListHeader;
            list.DrawItem += DrawErrorListItem;
            list.DrawSubItem += DrawErrorListSubItem;
            list.Disposed += delegate { ThemedErrorLists.Remove(list); };
            list.OwnerDraw = true;
            list.Invalidate();
        }

        private static void DrawErrorListHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (var brush = new SolidBrush(Color.FromArgb(55, 55, 58)))
                e.Graphics.FillRectangle(brush, e.Bounds);
            var rect = e.Bounds;
            rect.Inflate(-4, 0);
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            if (e.Header.TextAlign == HorizontalAlignment.Right)
                flags |= TextFormatFlags.Right;
            else if (e.Header.TextAlign == HorizontalAlignment.Center)
                flags |= TextFormatFlags.HorizontalCenter;
            else
                flags |= TextFormatFlags.Left;
            TextRenderer.DrawText(e.Graphics, e.Header.Text, e.Font, rect, TextColor, flags);
        }

        private static void DrawErrorListItem(object sender, DrawListViewItemEventArgs e)
        {
            // Значки, выделение и текст строк рисует стандартный контрол.
            e.DrawDefault = true;
        }

        private static void DrawErrorListSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            e.DrawDefault = true;
        }

        private static readonly ToolStripProfessionalRenderer DarkToolStripRenderer =
            new ToolStripProfessionalRenderer(new DarkToolStripColorTable());

        private sealed class DarkToolStripColorTable : ProfessionalColorTable
        {
            private static readonly Color BarColor = Color.FromArgb(55, 55, 55);
            private static readonly Color HoverColor = Color.FromArgb(80, 80, 80);
            public override Color ToolStripGradientBegin { get { return BarColor; } }
            public override Color ToolStripGradientMiddle { get { return BarColor; } }
            public override Color ToolStripGradientEnd { get { return BarColor; } }
            public override Color ToolStripBorder { get { return BarColor; } }
            public override Color ToolStripContentPanelGradientBegin { get { return BarColor; } }
            public override Color ToolStripContentPanelGradientEnd { get { return BarColor; } }
            public override Color ButtonSelectedGradientBegin { get { return HoverColor; } }
            public override Color ButtonSelectedGradientMiddle { get { return HoverColor; } }
            public override Color ButtonSelectedGradientEnd { get { return HoverColor; } }
            public override Color ButtonSelectedBorder { get { return HoverColor; } }
        }

        private static void ThemeBottomToolStrip(ToolStrip strip)
        {
            if (!object.ReferenceEquals(strip.Renderer, DarkToolStripRenderer))
                strip.Renderer = DarkToolStripRenderer;
            strip.BackColor = Color.FromArgb(55, 55, 55);
            strip.ForeColor = TextColor;
            foreach (ToolStripItem item in strip.Items)
            {
                item.ForeColor = TextColor;
                var combo = item as ToolStripComboBox;
                if (combo != null)
                {
                    combo.ComboBox.BackColor = Color.FromArgb(55, 55, 55);
                    combo.ComboBox.ForeColor = TextColor;
                }
            }
        }

        private static void LogShellError(Exception ex)
        {
            Debug.WriteLine("DdsDarkTheme shell: " + ex);
            if (shellErrorWritten)
                return;
            shellErrorWritten = true;
            try
            {
                System.IO.File.AppendAllText(LogPath,
                    Environment.NewLine + "Shell error: " + ex + Environment.NewLine);
            }
            catch (Exception logError)
            {
                Debug.WriteLine("DdsDarkTheme log: " + logError);
            }
        }

        private static void ApplyShellTheme()
        {
            var application = System.Windows.Application.Current;
            if (!shellDiagnosticsWritten)
            {
                var lines = new System.Collections.Generic.List<string>();
                lines.Add("Time: " + DateTime.Now);
                lines.Add("Application.Current: " + (application == null ? "null" : "found"));
                if (application != null)
                {
                    lines.Add("Window count: " + application.Windows.Count);
                    foreach (System.Windows.Window window in application.Windows)
                    {
                        lines.Add("Window: " + window.GetType().FullName +
                            "; title: " + window.Title +
                            "; dispatcher access: " + window.Dispatcher.CheckAccess());
                    }
                }
                try
                {
                    System.IO.File.WriteAllLines(LogPath, lines.ToArray());
                    shellDiagnosticsWritten = true;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("DdsDarkTheme log: " + ex);
                }
            }
            if (application == null)
                return;
            foreach (System.Windows.Window window in application.Windows)
            {
                if (window.GetType().Name != "WpfWorkbench")
                    continue;
                if (!window.Dispatcher.CheckAccess())
                {
                    window.Dispatcher.BeginInvoke(new Action(ApplyShellTheme));
                    return;
                }
                ApplyShellColors(window);
                ThemeDockingControls(window);
                FindAndThemeEditors(window);
                TryWriteUiDump(window);
            }
        }

        // Только редакторы метаданных: остальная WPF-оболочка и редактор
        // кода не должны получать эти цвета.
        private static readonly System.Windows.Media.Brush EditorBackground =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(37, 37, 38));
        private static readonly System.Windows.Media.Brush EditorText =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(225, 225, 225));
        private static readonly System.Windows.Media.Brush DisabledText =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(145, 145, 145));
        private static readonly System.Windows.Media.Brush InputBackground =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(51, 51, 55));
        private static readonly System.Windows.Media.Brush LinkText =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(86, 156, 214));

        private static void FindAndThemeEditors(System.Windows.DependencyObject element)
        {
            if (element.GetType().Name == "EditorViewControl")
            {
                ThemeEditorElement(element);
                return;
            }
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                FindAndThemeEditors(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static void ThemeEditorElement(System.Windows.DependencyObject element)
        {
            string previewType = element.GetType().FullName;
            if (previewType == "Sungero.DevelopmentStudio.Controls.FormVisualEditorControl" ||
                previewType == "Sungero.DevelopmentStudio.Editors.Controls.RibbonView")
                ThemeDesignerPreview(element);

            var frameworkElement = element as System.Windows.FrameworkElement;
            var textBrush = frameworkElement != null && !frameworkElement.IsEnabled
                ? DisabledText : EditorText;

            ThemeEditorScrollAndPropertyParts(element);

            var panel = element as System.Windows.Controls.Panel;
            if (panel != null)
                panel.SetCurrentValue(System.Windows.Controls.Panel.BackgroundProperty, EditorBackground);

            var userControl = element as System.Windows.Controls.UserControl;
            if (userControl != null)
                userControl.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, EditorBackground);

            // Фон TreeView и TabControl в шаблоне был явно белым.
            if (element is System.Windows.Controls.TreeView ||
                element is System.Windows.Controls.TabControl)
            {
                var treeControl = element as System.Windows.Controls.Control;
                treeControl.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, EditorBackground);
                var tree = element as System.Windows.Controls.TreeView;
                if (tree != null)
                    ThemeTreeSelection(tree);
            }
            var border = element as System.Windows.Controls.Border;
            if (border != null && border.Child is System.Windows.Controls.TextBlock &&
                IsLightTreeSelection(border.Background) && IsInsideSelectedEditorTreeItem(border))
            {
                // В DDS выбранный пункт при потере фокуса имеет светлый #D3D3D3.
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, TreeInactiveSelection);
            }
            if (border != null && frameworkElement != null)
            {
                var owner = frameworkElement.TemplatedParent;
                bool treeTemplate = owner is System.Windows.Controls.TreeView ||
                    owner is System.Windows.Controls.TabControl ||
                    (owner is System.Windows.Controls.ScrollViewer && HasTreeAncestor(element));
                if (treeTemplate)
                {
                    border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, EditorBackground);
                    border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, InputBackground);
                }
            }

            var textBlock = element as System.Windows.Controls.TextBlock;
            if (textBlock != null)
            {
                textBlock.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty, textBrush);
                ThemeInlines(textBlock.Inlines);
            }

            var control = element as System.Windows.Controls.Control;
            if (control != null)
                control.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty, textBrush);

            var textBox = element as System.Windows.Controls.Primitives.TextBoxBase;
            if (textBox != null)
            {
                textBox.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, InputBackground);
                textBox.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty, textBrush);
                return;
            }

            // Шаблоны комбобоксов и кнопок могут содержать собственные цвета.
            // Не перекрашиваем их внутренности вслепую.
            if (element is System.Windows.Controls.ComboBox ||
                element is System.Windows.Controls.Button)
                return;

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeEditorElement(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        // Пробный стиль только для визуального предпросмотра формы и ленты.
        // Привязанные к данным свойства не меняем.
        private static void ThemeDesignerPreview(System.Windows.DependencyObject element)
        {
            var control = element as System.Windows.Controls.Control;
            if (control != null)
            {
                bool editorControl = control is System.Windows.Controls.ComboBox ||
                    control is System.Windows.Controls.Primitives.ButtonBase ||
                    control is System.Windows.Controls.Primitives.TextBoxBase;
                if (editorControl && IsLightMenuBrush(control.Background) &&
                    !System.Windows.Data.BindingOperations.IsDataBound(control, System.Windows.Controls.Control.BackgroundProperty))
                    control.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, InputBackground);
                if (editorControl &&
                    !System.Windows.Data.BindingOperations.IsDataBound(control, System.Windows.Controls.Control.ForegroundProperty))
                    control.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty,
                        control.IsEnabled ? EditorText : DisabledText);
            }

            var border = element as System.Windows.Controls.Border;
            if (border != null && IsLightMenuBrush(border.Background) &&
                !System.Windows.Data.BindingOperations.IsDataBound(border, System.Windows.Controls.Border.BackgroundProperty))
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, InputBackground);

            var panel = element as System.Windows.Controls.Panel;
            if (panel != null && IsLightMenuBrush(panel.Background) &&
                !System.Windows.Data.BindingOperations.IsDataBound(panel, System.Windows.Controls.Panel.BackgroundProperty))
                panel.SetCurrentValue(System.Windows.Controls.Panel.BackgroundProperty, EditorBackground);

            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
            {
                bool insidePreview = HasVisualAncestor(text, "Sungero.DevelopmentStudio.Controls.DropDownEditorPreview") ||
                    HasVisualAncestor(text, "Sungero.DevelopmentStudio.Controls.NumericEditorPreview") ||
                    HasVisualAncestor(text, "Sungero.DevelopmentStudio.Editors.Controls.RibbonView");
                if (insidePreview && IsLightMenuBrush(text.Background) &&
                    !System.Windows.Data.BindingOperations.IsDataBound(text, System.Windows.Controls.TextBlock.BackgroundProperty))
                    text.SetCurrentValue(System.Windows.Controls.TextBlock.BackgroundProperty, InputBackground);
                if (!System.Windows.Data.BindingOperations.IsDataBound(text, System.Windows.Controls.TextBlock.ForegroundProperty))
                    text.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty,
                        text.IsEnabled ? EditorText : DisabledText);
            }

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeDesignerPreview(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        // Ограничено редактором метаданных: менять стили бизнес-данных не требуется.
        private static readonly System.Windows.Media.Brush ScrollTrackBrush =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 48));
        private static readonly System.Windows.Media.Brush ScrollThumbBrush =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 100, 104));
        private static readonly System.Windows.Media.Brush ScrollBorderBrush =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(75, 75, 78));

        private static void ThemeEditorScrollAndPropertyParts(System.Windows.DependencyObject element)
        {
            bool insideScroll = HasVisualAncestor(element, "System.Windows.Controls.Primitives.ScrollBar");
            bool insideThumb = HasVisualAncestor(element, "System.Windows.Controls.Primitives.Thumb");
            bool insidePropertyGrid = HasVisualAncestor(element, "Xceed.Wpf.Toolkit.PropertyGrid.PropertyGrid");
            var border = element as System.Windows.Controls.Border;
            if (border != null && insideScroll)
            {
                // Не меняем прозрачные области и сохраняем размеры и события скролла.
                if (IsLightSolidBrush(border.Background))
                    border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty,
                        insideThumb ? ScrollThumbBrush : ScrollTrackBrush);
                if (border.BorderBrush != null && IsLightSolidBrush(border.BorderBrush))
                    border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, ScrollBorderBrush);
            }
            else if (border != null && insidePropertyGrid)
            {
                // Белый и стандартный светло-серый фон шаблона PropertyGrid.
                if (IsLightSolidBrush(border.Background))
                    border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, EditorBackground);
                if (border.BorderBrush != null && IsLightSolidBrush(border.BorderBrush))
                    border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, ScrollBorderBrush);
            }
            var shape = element as System.Windows.Shapes.Path;
            if (shape != null && insideScroll)
                shape.SetCurrentValue(System.Windows.Shapes.Shape.FillProperty, EditorText);
            var thumb = element as System.Windows.Controls.Primitives.Thumb;
            if (thumb != null && insideScroll)
                thumb.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, ScrollThumbBrush);
        }

        private static bool IsLightSolidBrush(System.Windows.Media.Brush brush)
        {
            var solid = brush as System.Windows.Media.SolidColorBrush;
            if (solid == null || solid.Opacity <= 0)
                return false;
            var color = solid.Color;
            return color.A > 0 && color.R >= 220 && color.G >= 220 && color.B >= 220;
        }

        private static bool HasVisualAncestor(System.Windows.DependencyObject element, string typeName)
        {
            for (var current = element; current != null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
            {
                if (current.GetType().FullName == typeName)
                    return true;
                if (current.GetType().Name == "EditorViewControl")
                    return false;
            }
            return false;
        }

        private static readonly System.Windows.Media.Brush TreeActiveSelection =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(38, 79, 120));
        private static readonly System.Windows.Media.Brush TreeInactiveSelection =
            new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(70, 70, 70));

        private static void ThemeTreeSelection(System.Windows.Controls.TreeView tree)
        {
            // Переопределения локальны для дерева, не для всего приложения.
            SetLocalResource(tree.Resources, System.Windows.SystemColors.HighlightBrushKey, TreeActiveSelection);
            SetLocalResource(tree.Resources, System.Windows.SystemColors.HighlightTextBrushKey, EditorText);
            SetLocalResource(tree.Resources, System.Windows.SystemColors.InactiveSelectionHighlightBrushKey, TreeInactiveSelection);
            SetLocalResource(tree.Resources, System.Windows.SystemColors.InactiveSelectionHighlightTextBrushKey, EditorText);
            RegisterTreeFocusEvents(tree);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Controls.TreeView, object>
            ObservedEditorTrees = new System.Runtime.CompilerServices.ConditionalWeakTable<System.Windows.Controls.TreeView, object>();

        private static void RegisterTreeFocusEvents(System.Windows.Controls.TreeView tree)
        {
            object marker;
            if (ObservedEditorTrees.TryGetValue(tree, out marker))
                return;
            ObservedEditorTrees.Add(tree, new object());
            tree.GotKeyboardFocus += EditorTreeFocusChanged;
            tree.LostKeyboardFocus += EditorTreeFocusChanged;
            tree.SelectedItemChanged += EditorTreeSelectionChanged;
        }

        private static void EditorTreeFocusChanged(object sender, System.Windows.Input.KeyboardFocusChangedEventArgs e)
        {
            ScheduleTreeRefresh(sender as System.Windows.Controls.TreeView);
        }

        private static void EditorTreeSelectionChanged(object sender, System.Windows.RoutedPropertyChangedEventArgs<object> e)
        {
            ScheduleTreeRefresh(sender as System.Windows.Controls.TreeView);
        }

        private static void ScheduleTreeRefresh(System.Windows.Controls.TreeView tree)
        {
            if (tree == null || tree.Dispatcher.HasShutdownStarted)
                return;
            tree.Dispatcher.BeginInvoke(new Action(delegate
            {
                try { if (tree.IsLoaded) ThemeEditorElement(tree); }
                catch (Exception ex) { Debug.WriteLine("DdsDarkTheme tree selection: " + ex); }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static bool IsLightTreeSelection(System.Windows.Media.Brush brush)
        {
            var solid = brush as System.Windows.Media.SolidColorBrush;
            if (solid == null || solid.Opacity <= 0)
                return false;
            var c = solid.Color;
            return c.A > 0 && c.R >= 190 && c.G >= 190 && c.B >= 190;
        }

        private static bool IsInsideSelectedEditorTreeItem(System.Windows.DependencyObject element)
        {
            for (var current = element; current != null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
            {
                if (current.GetType().FullName == "Sungero.DevelopmentStudio.Controls.TreeViewLineItem")
                {
                    var item = current as System.Windows.Controls.TreeViewItem;
                    if (item != null)
                        return item.IsSelected;
                    var selected = current.GetType().GetProperty("IsSelected", BindingFlags.Instance | BindingFlags.Public);
                    return selected != null && selected.PropertyType == typeof(bool) && (bool)selected.GetValue(current, null);
                }
                if (current.GetType().Name == "EditorViewControl")
                    return false;
            }
            return false;
        }

        private static void SetLocalResource(System.Windows.ResourceDictionary resources,
            object key, System.Windows.Media.Brush value)
        {
            if (!resources.Contains(key) || !object.ReferenceEquals(resources[key], value))
                resources[key] = value;
        }

        private static bool HasTreeAncestor(System.Windows.DependencyObject element)
        {
            for (var current = element; current != null; current = System.Windows.Media.VisualTreeHelper.GetParent(current))
            {
                if (current is System.Windows.Controls.TreeView)
                    return true;
                if (current.GetType().Name == "EditorViewControl")
                    return false;
            }
            return false;
        }

        private static void ThemeInlines(System.Windows.Documents.InlineCollection inlines)
        {
            foreach (System.Windows.Documents.Inline inline in inlines)
            {
                var hyperlink = inline as System.Windows.Documents.Hyperlink;
                if (hyperlink != null)
                    hyperlink.SetCurrentValue(System.Windows.Documents.TextElement.ForegroundProperty, LinkText);
                var span = inline as System.Windows.Documents.Span;
                if (span != null)
                    ThemeInlines(span.Inlines);
            }
        }

        // Однократная диагностика видимых контролов, без текста документов.
        private static void TryWriteUiDump(System.Windows.Window window)
        {
            string trigger = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(), "DdsDarkTheme-ui.capture");
            bool requested = System.IO.File.Exists(trigger);
            if (!requested && (uiDumpWritten || UiDumpClock.Elapsed.TotalSeconds < 10 ||
                !ContainsEditorView(window)))
                return;
            try
            {
                var lines = new System.Collections.Generic.List<string>();
                lines.Add("DDS UI control inventory; no control text is collected.");
                lines.Add("Time: " + DateTime.Now);
                WriteWpfControls(window, "WPF", lines, 0);
                WriteKnownPads(lines);
                string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DdsDarkTheme-ui.log");
                System.IO.File.WriteAllLines(path, lines.ToArray());
                uiDumpWritten = true;
                if (requested)
                    System.IO.File.Delete(trigger);
            }
            catch (Exception ex)
            {
                uiDumpWritten = true;
                LogShellError(ex);
            }
        }

        private static bool ContainsEditorView(System.Windows.DependencyObject item)
        {
            var fe = item as System.Windows.FrameworkElement;
            if (item.GetType().Name == "EditorViewControl" && fe != null && fe.IsVisible)
                return true;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(item);
            for (int i = 0; i < count; i++)
                if (ContainsEditorView(System.Windows.Media.VisualTreeHelper.GetChild(item, i)))
                    return true;
            return false;
        }

        private static void WriteKnownPads(System.Collections.Generic.List<string> lines)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "ICSharpCode.SharpDevelop")
                    continue;
                foreach (string name in new string[] {
                    "ICSharpCode.SharpDevelop.Gui.CompilerMessageView",
                    "ICSharpCode.SharpDevelop.Gui.ErrorListPad" })
                {
                    var type = assembly.GetType(name);
                    var field = type == null ? null : type.GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
                    var instance = field == null ? null : field.GetValue(null);
                    var property = type == null ? null : type.GetProperty("Control", BindingFlags.Public | BindingFlags.Instance);
                    var root = instance == null || property == null ? null : property.GetValue(instance, null) as Control;
                    if (root != null && !root.IsDisposed)
                        WriteWinFormsControls(root, "PAD:" + name, lines, 0);
                    else
                        lines.Add("PAD:" + name + " not created");
                }
                return;
            }
        }

        private static void WriteWpfControls(System.Windows.DependencyObject item, string path,
            System.Collections.Generic.List<string> lines, int depth)
        {
            if (depth > 150 || lines.Count >= 25000)
                return;
            var fe = item as System.Windows.FrameworkElement;
            var ctrl = item as System.Windows.Controls.Control;
            var panel = item as System.Windows.Controls.Panel;
            var border = item as System.Windows.Controls.Border;
            var sb = new System.Text.StringBuilder();
            sb.Append(path).Append(" type=").Append(item.GetType().FullName);
            if (fe != null)
                sb.Append(" size=").Append((int)fe.ActualWidth).Append('x').Append((int)fe.ActualHeight)
                    .Append(" visible=").Append(fe.IsVisible);
            System.Windows.DependencyProperty backgroundProperty = null;
            if (ctrl != null)
            {
                sb.Append(" bg=").Append(ctrl.Background).Append(" fg=").Append(ctrl.Foreground);
                backgroundProperty = System.Windows.Controls.Control.BackgroundProperty;
            }
            else if (panel != null)
            {
                sb.Append(" bg=").Append(panel.Background);
                backgroundProperty = System.Windows.Controls.Panel.BackgroundProperty;
            }
            else if (border != null)
            {
                sb.Append(" bg=").Append(border.Background).Append(" border=").Append(border.BorderBrush);
                backgroundProperty = System.Windows.Controls.Border.BackgroundProperty;
            }
            else if (item is System.Windows.Controls.TextBlock)
            {
                var text = (System.Windows.Controls.TextBlock)item;
                sb.Append(" bg=").Append(text.Background).Append(" fg=").Append(text.Foreground);
                backgroundProperty = System.Windows.Controls.TextBlock.BackgroundProperty;
            }
            else if (item is System.Windows.Shapes.Shape)
            {
                var shape = (System.Windows.Shapes.Shape)item;
                sb.Append(" fill=").Append(shape.Fill).Append(" stroke=").Append(shape.Stroke);
            }
            if (fe != null && fe.TemplatedParent != null)
                sb.Append(" templateOwner=").Append(fe.TemplatedParent.GetType().FullName);
            if (backgroundProperty != null)
            {
                var source = System.Windows.DependencyPropertyHelper.GetValueSource(item, backgroundProperty);
                sb.Append(" bgSource=").Append(source.BaseValueSource)
                    .Append(" bgBinding=").Append(System.Windows.Data.BindingOperations.IsDataBound(item, backgroundProperty));
            }
            lines.Add(sb.ToString());

            if (IsWindowsFormsHost(item.GetType()))
            {
                var childProperty = item.GetType().GetProperty("Child");
                var child = childProperty == null ? null : childProperty.GetValue(item, null) as Control;
                if (child != null)
                    WriteWinFormsControls(child, path + "/WF", lines, depth + 1);
            }
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(item);
            for (int i = 0; i < count; i++)
                WriteWpfControls(System.Windows.Media.VisualTreeHelper.GetChild(item, i),
                    path + "/" + i, lines, depth + 1);
        }

        private static bool IsWindowsFormsHost(Type type)
        {
            while (type != null)
            {
                if (type.FullName == "System.Windows.Forms.Integration.WindowsFormsHost")
                    return true;
                type = type.BaseType;
            }
            return false;
        }

        private static void WriteWinFormsControls(Control control, string path,
            System.Collections.Generic.List<string> lines, int depth)
        {
            if (depth > 150 || lines.Count >= 25000 || control.IsDisposed)
                return;
            lines.Add(path + " type=" + control.GetType().FullName +
                " size=" + control.Width + "x" + control.Height +
                " visible=" + control.Visible + " bg=" + control.BackColor +
                " fg=" + control.ForeColor);
            var strip = control as ToolStrip;
            if (strip != null)
                lines.Add(path + " renderer=" + (strip.Renderer == null ? "null" : strip.Renderer.GetType().FullName));
            var tree = control as TreeView;
            if (tree != null && tree.SelectedNode != null)
                lines.Add(path + " selected-node-bg=" + tree.SelectedNode.BackColor +
                    " selected-node-fg=" + tree.SelectedNode.ForeColor + " focused=" + tree.Focused);
            for (int i = 0; i < control.Controls.Count; i++)
                WriteWinFormsControls(control.Controls[i], path + "/" + i, lines, depth + 1);
        }

        // Рамки и подложки, принадлежащие шаблонам AvalonDock.
        // Оформление WPF-полос прокрутки; нативные WinForms-скроллы сюда не входят.
        private static void ThemeWpfScrollBar(System.Windows.DependencyObject element, bool inThumb)
        {
            var thumb = element as System.Windows.Controls.Primitives.Thumb;
            if (thumb != null)
            {
                inThumb = true;
                thumb.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, ScrollThumbBrush);
            }
            var scroll = element as System.Windows.Controls.Primitives.ScrollBar;
            if (scroll != null)
            {
                scroll.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, ScrollTrackBrush);
                scroll.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty, EditorText);
            }
            var border = element as System.Windows.Controls.Border;
            if (border != null)
            {
                if (IsLightSolidBrush(border.Background))
                    border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty,
                        inThumb ? ScrollThumbBrush : ScrollTrackBrush);
                if (IsLightSolidBrush(border.BorderBrush))
                    border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, ScrollBorderBrush);
            }
            var arrow = element as System.Windows.Shapes.Path;
            if (arrow != null)
                arrow.SetCurrentValue(System.Windows.Shapes.Shape.FillProperty, EditorText);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeWpfScrollBar(System.Windows.Media.VisualTreeHelper.GetChild(element, i), inThumb);
        }

        // У найденной панели поиска корневой DockPanel содержит ровно ToolBar и ContentPresenter.
        // Признак дополнительно ограничен содержимым AvalonDock DockablePane.
        private static bool IsDockSearchPanel(System.Windows.DependencyObject element)
        {
            var panel = element as System.Windows.Controls.DockPanel;
            if (panel == null || !HasVisualAncestor(element, "AvalonDock.DockablePane"))
                return false;
            var parent = System.Windows.Media.VisualTreeHelper.GetParent(element);
            if (!(parent is System.Windows.Controls.ContentPresenter))
                return false;
            if (System.Windows.Media.VisualTreeHelper.GetChildrenCount(panel) != 2)
                return false;
            return System.Windows.Media.VisualTreeHelper.GetChild(panel, 0) is System.Windows.Controls.ToolBar &&
                System.Windows.Media.VisualTreeHelper.GetChild(panel, 1) is System.Windows.Controls.ContentPresenter;
        }

        private static void ThemeDockSearchPanel(System.Windows.DependencyObject element)
        {
            if (element is System.Windows.Controls.Primitives.ScrollBar)
            {
                ThemeWpfScrollBar(element, false);
                return;
            }
            var panel = element as System.Windows.Controls.Panel;
            if (panel != null && (element is System.Windows.Controls.DockPanel || IsLightMenuBrush(panel.Background)))
                panel.SetCurrentValue(System.Windows.Controls.Panel.BackgroundProperty, EditorBackground);
            var border = element as System.Windows.Controls.Border;
            if (border != null && IsLightMenuBrush(border.Background))
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, EditorBackground);
            var control = element as System.Windows.Controls.Control;
            if (control != null)
            {
                if (control is System.Windows.Controls.ToolBar || control is System.Windows.Controls.TreeView ||
                    control is System.Windows.Controls.ListView || control is System.Windows.Controls.Primitives.TextBoxBase)
                    control.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, InputBackground);
                control.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty,
                    control.IsEnabled ? EditorText : DisabledText);
            }
            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
                text.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty,
                    text.IsEnabled ? EditorText : DisabledText);
            if (element is System.Windows.Controls.Primitives.TextBoxBase)
                return;
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeDockSearchPanel(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static void ThemeDockingControls(System.Windows.DependencyObject element)
        {
            if (element is System.Windows.Controls.Primitives.ScrollBar)
            {
                ThemeWpfScrollBar(element, false);
                return;
            }
            if (IsDockSearchPanel(element))
            {
                ThemeDockSearchPanel(element);
                return;
            }
            string typeName = element.GetType().FullName;
            if (typeName == "AvalonDock.DockingManager" || typeName == "AvalonDock.DocumentPane")
            {
                var control = element as System.Windows.Controls.Control;
                if (control != null)
                    control.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, EditorBackground);
            }
            var frameworkElement = element as System.Windows.FrameworkElement;
            var border = element as System.Windows.Controls.Border;
            if (border != null && frameworkElement != null && frameworkElement.TemplatedParent != null)
            {
                string owner = frameworkElement.TemplatedParent.GetType().FullName;
                if (owner == "AvalonDock.DockingManager" || owner == "AvalonDock.DocumentPane")
                {
                    if (border.Background != null && border.Background.Opacity > 0)
                        border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, EditorBackground);
                    if (border.BorderBrush != null)
                        border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, InputBackground);
                }
            }
            if (typeName == "AvalonDock.DocumentTabPanel" || typeName == "AvalonDock.DockableTabPanel")
            {
                ThemeDockTabs(element);
                return;
            }
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeDockingControls(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static void ThemeDockTabs(System.Windows.DependencyObject panel)
        {
            // Фон свободной части полосы нижних вкладок AvalonDock.
            if (panel.GetType().FullName == "AvalonDock.DockableTabPanel")
            {
                var tabPanel = panel as System.Windows.Controls.Panel;
                if (tabPanel != null)
                    tabPanel.SetCurrentValue(System.Windows.Controls.Panel.BackgroundProperty, InputBackground);
            }
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(panel);
            for (int i = 0; i < count; i++)
            {
                var tab = System.Windows.Media.VisualTreeHelper.GetChild(panel, i);
                string type = tab.GetType().FullName;
                if (type == "ICSharpCode.SharpDevelop.Gui.AvalonWorkbenchWindow" ||
                    type == "ICSharpCode.SharpDevelop.Gui.AvalonPadContent")
                {
                    bool selected = false;
                    var property = tab.GetType().GetProperty("IsSelected", BindingFlags.Instance | BindingFlags.Public);
                    if (property != null && property.PropertyType == typeof(bool))
                        selected = (bool)property.GetValue(tab, null);
                    var brush = selected ? InputBackground : EditorBackground;
                    ThemeDockTabParts(tab, tab, brush);
                }
            }
        }

        private static void ThemeDockTabParts(System.Windows.DependencyObject element,
            System.Windows.DependencyObject tab, System.Windows.Media.Brush background)
        {
            var fe = element as System.Windows.FrameworkElement;
            var border = element as System.Windows.Controls.Border;
            if (border != null && fe != null && object.ReferenceEquals(fe.TemplatedParent, tab))
            {
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, background);
                border.SetCurrentValue(System.Windows.Controls.Border.BorderBrushProperty, InputBackground);
            }
            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
                text.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty, EditorText);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeDockTabParts(System.Windows.Media.VisualTreeHelper.GetChild(element, i), tab, background);
        }

        private static readonly System.Collections.Generic.HashSet<System.Windows.Controls.Menu> ThemedMenus =
            new System.Collections.Generic.HashSet<System.Windows.Controls.Menu>();

        private static void RegisterMenuTheme(System.Windows.Controls.Menu menu)
        {
            if (ThemedMenus.Contains(menu))
                return;
            ThemedMenus.Add(menu);
            menu.AddHandler(System.Windows.Controls.MenuItem.SubmenuOpenedEvent,
                new System.Windows.RoutedEventHandler(OnSubmenuOpened), true);
        }

        private static void OnSubmenuOpened(object sender, System.Windows.RoutedEventArgs e)
        {
            var menu = sender as System.Windows.Controls.Menu;
            if (menu == null)
                return;
            // Popup отображается отдельным визуальным деревом.
            menu.Dispatcher.BeginInvoke(new Action(delegate
            {
                try { ThemeMenuPopups(menu); }
                catch (Exception ex) { LogShellError(ex); }
            }), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private static void ThemeMenuPopups(System.Windows.DependencyObject element)
        {
            var popup = element as System.Windows.Controls.Primitives.Popup;
            if (popup != null && popup.IsOpen && popup.Child != null)
                ThemeMenuPopupElement(popup.Child);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeMenuPopups(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static void ThemeMenuPopupElement(System.Windows.DependencyObject element)
        {
            var item = element as System.Windows.Controls.MenuItem;
            if (item != null)
            {
                item.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty,
                    item.IsEnabled ? EditorText : DisabledText);
            }
            var border = element as System.Windows.Controls.Border;
            if (border != null && IsLightMenuBrush(border.Background))
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, InputBackground);
            var panel = element as System.Windows.Controls.Panel;
            if (panel != null && IsLightMenuBrush(panel.Background))
                panel.SetCurrentValue(System.Windows.Controls.Panel.BackgroundProperty, InputBackground);
            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
                text.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty,
                    text.IsEnabled ? EditorText : DisabledText);
            var nestedPopup = element as System.Windows.Controls.Primitives.Popup;
            if (nestedPopup != null && nestedPopup.IsOpen && nestedPopup.Child != null)
                ThemeMenuPopupElement(nestedPopup.Child);
            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeMenuPopupElement(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static bool IsLightMenuBrush(System.Windows.Media.Brush brush)
        {
            if (IsLightSolidBrush(brush))
                return true;
            var gradient = brush as System.Windows.Media.GradientBrush;
            if (gradient == null || gradient.GradientStops.Count == 0 || gradient.Opacity <= 0)
                return false;
            foreach (System.Windows.Media.GradientStop stop in gradient.GradientStops)
            {
                var c = stop.Color;
                if (c.A == 0 || c.R < 200 || c.G < 200 || c.B < 200)
                    return false;
            }
            return true;
        }

        // Только строка состояния главного окна, не панели открытых форм.
        private static void ThemeStatusBar(System.Windows.DependencyObject element)
        {
            if (element is System.Windows.Controls.ProgressBar)
                return;

            var control = element as System.Windows.Controls.Control;
            if (control is System.Windows.Controls.Primitives.StatusBar ||
                control is System.Windows.Controls.Primitives.StatusBarItem)
            {
                control.SetCurrentValue(System.Windows.Controls.Control.BackgroundProperty, InputBackground);
                control.SetCurrentValue(System.Windows.Controls.Control.ForegroundProperty, EditorText);
            }

            var border = element as System.Windows.Controls.Border;
            if (border != null && IsLightSolidBrush(border.Background))
                border.SetCurrentValue(System.Windows.Controls.Border.BackgroundProperty, InputBackground);

            var text = element as System.Windows.Controls.TextBlock;
            if (text != null)
                text.SetCurrentValue(System.Windows.Controls.TextBlock.ForegroundProperty,
                    text.IsEnabled ? EditorText : DisabledText);

            int count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
                ThemeStatusBar(System.Windows.Media.VisualTreeHelper.GetChild(element, i));
        }

        private static void ApplyShellColors(System.Windows.Window window)
        {
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = window.GetType();
            var background = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(65, 65, 65));
            var foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(235, 235, 235));

            var menuField = type.GetField("mainMenu", flags);
            var menu = menuField == null ? null :
                menuField.GetValue(window) as System.Windows.Controls.Menu;
            if (menu != null)
            {
                menu.Background = background;
                menu.Foreground = foreground;
                RegisterMenuTheme(menu);
                ThemeMenuPopups(menu);
            }

            var statusBarField = type.GetField("statusBar", flags);
            var statusBar = statusBarField == null ? null :
                statusBarField.GetValue(window) as System.Windows.DependencyObject;
            if (statusBar != null)
                ThemeStatusBar(statusBar);

            var toolbarField = type.GetField("toolBars", flags);
            var toolbars = toolbarField == null ? null :
                toolbarField.GetValue(window) as System.Windows.Controls.ToolBar[];
            if (toolbars == null)
                return;
            foreach (var toolbar in toolbars)
            {
                if (toolbar == null)
                    continue;
                toolbar.Background = background;
                toolbar.Foreground = foreground;
            }
        }
    }
}
