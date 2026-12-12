using System.Globalization;
using Meitou.Data.Ui;

namespace VehicleFramework.Display;

/// <summary>
/// The vehicle window's widgets (<see cref="VehicleWindow"/>): a tab control with a page of rows of a name and a value for each group of
/// figures, the first with a warning under its rows, and last the doll's page (the doll's panel with the picture and the slots' blocks, a
/// button named after its slot and the slot's state under it, right on the parchment, or an open slot's view: a back button, the slot's name
/// and the captions of its component's own slots). A page's row may have two tick buttons beside its value (the Fuel tab's switches), and a
/// note in wrapped text under its rows. The window places each one by its name at every drawing and hides the spare ones, so the layout itself gives no positions.
/// </summary>
static class VehicleWindowLayout
{
    internal const string Screen = "vehicle-info";

    internal const string Root = "Root";

    /// <summary>
    /// The widget that fills the window's inside: the slots are placed from its corner.
    /// </summary>
    internal const string Area = "Area";

    internal const string Doll = "Doll", Picture = "Picture", Warning = "Warning", Back = "Back", Title = "Title";

    /// <summary>
    /// The tab control and the doll's page in it.
    /// </summary>
    internal const string Tabs = "Tabs", DollPage = "DollPage";

    /// <summary>
    /// The pages of figures, the rows on each, the slots' blocks and the captions of an open slot's component's own slots (a vehicle with more
    /// shows the first ones).
    /// </summary>
    internal const int Pages = 4, Rows = 12, Blocks = 24, Fittings = 8;

    /// <summary>
    /// What the game's window template takes of a window round its inside, in template pixels: the borders, and the caption
    /// over it.
    /// </summary>
    internal const float FrameLeft = 3, FrameTop = 41, FrameRight = 3, FrameBottom = 4;

    internal const string LightInk = "0.894737 0.860072 0.811019", DimInk = "0.62 0.58 0.52", BadInk = "0.93 0.36 0.27";

    /// <summary>
    /// The inks of a slot's state on the doll's parchment: what is installed, an empty slot, and an empty slot the vehicle can't
    /// move without.
    /// </summary>
    internal const string ParchmentInk = "0.13 0.1 0.08", ParchmentDimInk = "0.27 0.24 0.21", ParchmentBadInk = "0.7 0.16 0.1";

    /// <summary>
    /// A caption on the doll's parchment: the font of the game's own captions over its equipment slots, in an ink a little darker
    /// than theirs (0.33 0.28 0.24), which is hard to read at a glance.
    /// </summary>
    internal const string HeadingSkin = "Kenshi_TextboxPaintedText_Large", HeadingInk = "0.8 0.47 0.27";

    internal const string CaptionFont = "Kenshi_PaintedTextFont_Medium", CaptionInk = "0.24 0.2 0.17";

    /// <summary>
    /// The buttons' skin: the game's plain one.
    /// </summary>
    const string ButtonSkin = "Kenshi_Button1";

    /// <summary>
    /// A switch's skin: the game's tick button (its Repeat Queue's).
    /// </summary>
    const string TickSkin = "Kenshi_TickButton1";

    /// <summary>
    /// A slot's state under its button: a lighter strip of parchment with a frame, so the block's edge, where a leader line ends, shows.
    /// </summary>
    const string StatusSkin = "Kenshi_GenericTextBoxFlatSmallSkin";

    /// <summary>
    /// The page of figures number <paramref name="page"/>, and the name and the value of its row <paramref name="row"/>.
    /// </summary>
    internal static string Page(int page) => "Page" + N(page);

    internal static string Name(int page, int row) => "Name" + N(page) + "_" + N(row);

    internal static string Value(int page, int row) => "Value" + N(page) + "_" + N(row);

    /// <summary>
    /// The tick button for switch <paramref name="which"/> of row <paramref name="row"/> of page of figures <paramref name="page"/>, and the
    /// page's note.
    /// </summary>
    internal static string Switch(int page, int row, Vehicles.FuelSwitch which) => which + N(page) + "_" + N(row);

    internal static string Note(int page) => "Note" + N(page);

    /// <summary>
    /// The painted heading that row <paramref name="row"/> of page of figures <paramref name="page"/> shows in place of a name and a value.
    /// </summary>
    internal static string Heading(int page, int row) => "Heading" + N(page) + "_" + N(row);

    /// <summary>
    /// The binding key of the caption of the tab shown at <paramref name="index"/>.
    /// </summary>
    internal static string TabCaption(int index) => Tabs + "@tab" + N(index);

    /// <summary>
    /// The button of shown slot number <paramref name="block"/>, and the slot's state under it.
    /// </summary>
    internal static string Button(int block) => "Button" + N(block);

    internal static string Status(int block) => "Status" + N(block);

    /// <summary>
    /// The caption over the open slot's component's own slot number <paramref name="fitting"/>.
    /// </summary>
    internal static string Fitting(int fitting) => "Fitting" + N(fitting);

    internal static MyGuiLayout Build()
    {
        var blocks = string.Join('\n', Enumerable.Range(0, Blocks).Select(m => $"""
            {ButtonWidget(Button(m))}
            {Label(Status(m), LightInk, align: "Center", skin: StatusSkin)}
            """));
        var fittings = string.Join('\n', Enumerable.Range(0, Fittings).Select(f => Label(Fitting(f), CaptionInk, font: CaptionFont, align: "Center")));
        var pages = string.Join('\n', Enumerable.Range(0, Pages).Select(Figures));
        return MyGuiReader.ParseLayout($"""
            <MyGUI type="Layout">
              <Widget type="Window" skin="Kenshi_WindowCX" position_real="0 0 0.4 0.4" layer="Window" name="{Root}">
                <Property key="Caption" value="VEHICLE"/>
                <Widget type="Widget" skin="PanelEmpty" position_real="0 0 1 1" name="{Area}">
                  <Widget type="TabControl" skin="Kenshi_TabControl" position_real="0 0 1 1" name="{Tabs}">
                    <Property key="Ellipsize" value="true"/>
                    {pages}
                    <Widget type="TabItem" skin="PanelEmpty" position_real="0 0 1 1" name="{DollPage}">
                      <Widget type="Widget" skin="Kenshi_GenericTextBoxSkin" position_real="0 0 1 1" name="{Doll}"/>
                      {Image(Picture)}
                      {blocks}
                      {ButtonWidget(Back)}
                      {Label(Title, CaptionInk, font: CaptionFont, align: "Center")}
                      {fittings}
                    </Widget>
                  </Widget>
                </Widget>
              </Widget>
            </MyGUI>
            """);
    }

    /// <summary>
    /// The page of figures number <paramref name="page"/>: its rows of a name and a value.
    /// </summary>
    static string Figures(int page) => $"""
        <Widget type="TabItem" skin="PanelEmpty" position_real="0 0 1 1" name="{Page(page)}">
          {string.Join('\n', Enumerable.Range(0, Rows).Select(r => Label(Name(page, r), DimInk) + "\n" + Label(Value(page, r), LightInk) + "\n" + TickWidget(Switch(page, r, Vehicles.FuelSwitch.Use)) + "\n" + TickWidget(Switch(page, r, Vehicles.FuelSwitch.Gives)) + "\n" + TickWidget(Switch(page, r, Vehicles.FuelSwitch.Takes)) + "\n" + HeadingWidget(Heading(page, r))))}
          {Label(Note(page), DimInk, wrap: true, align: "Left Top")}
          {(page == 0 ? Label(Warning, BadInk, wrap: true) : "")}
        </Widget>
        """;

    static string ButtonWidget(string name) => $"""<Widget type="Button" skin="{ButtonSkin}" position_real="0 0 0.1 0.1" name="{name}"/>""";

    static string TickWidget(string name) => $"""<Widget type="Button" skin="{TickSkin}" position_real="0 0 0.1 0.1" name="{name}"/>""";

    /// <summary>
    /// A heading over a group of rows: the game's painted heading in its rust, as the notice window's.
    /// </summary>
    static string HeadingWidget(string name) => $"""
        <Widget type="TextBox" skin="{HeadingSkin}" position_real="0 0 0.4 0.1" name="{name}">
          <Property key="TextAlign" value="Left VCenter"/><Property key="TextColour" value="{HeadingInk}"/>
        </Widget>
        """;

    static string Image(string name) => $"""<Widget type="ImageBox" skin="ImageBox" position_real="0 0 0.1 0.1" name="{name}"/>""";

        static string Label(string name, string ink, bool wrap = false, string font = "Kenshi_StandardFont_Medium", string align = "Left VCenter", string skin = "Kenshi_TextBoxEmptySkin") => $"""
        <Widget type="TextBox" skin="{skin}" position_real="0 0 0.4 0.1" name="{name}">
          <Property key="FontName" value="{font}"/><Property key="TextAlign" value="{align}"/>
          <Property key="TextColour" value="{ink}"/><Property key="WordWrap" value="{(wrap ? "true" : "false")}"/>
        </Widget>
        """;

    static string N(int v) => v.ToString(CultureInfo.InvariantCulture);
}
