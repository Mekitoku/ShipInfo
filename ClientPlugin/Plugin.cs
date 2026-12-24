using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using Sandbox;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.GameSystems;
using Sandbox.Game.GameSystems.Conveyors;
using Sandbox.Game.Gui;
using Sandbox.Graphics.GUI;
using VRage;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ObjectBuilders;
using VRage.Plugins;
using VRage.Utils;

namespace ShipInfo
{
    /// <summary>
    /// Makes the grid information on the Info tab of the terminal cover exactly the current ship:
    /// the grid and its subgrids on rotors, hinges and pistons, but nothing docked by a connector.
    /// It only changes the displayed text, never the blocks.
    /// </summary>
    public class Plugin : IPlugin
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static |
                                         BindingFlags.Public | BindingFlags.NonPublic;

        // The mass changes with the cargo, and subgrids can change without the game noticing here.
        private const int RefreshInterval = 60;

        // Rows of the list in the order of the game. The last row (shapes) is left alone,
        // because its limit applies to each grid on its own.
        private enum Row
        {
            Blocks, NonArmor, Pcu, Conveyors, Thrusters, Lights, Reflectors,
            GravityGenerators, VirtualMass, Triangles, MassFull, MassDry, Shapes, Count
        }

        // Text keys of the game. The PCU row has a fixed text.
        private static readonly string[] TextKeys =
        {
            "TerminalTab_Info_Blocks", "TerminalTab_Info_NonArmor", null, "TerminalTab_Info_Conveyors",
            "TerminalTab_Info_Thrusters", "TerminalTab_Info_Lights", "TerminalTab_Info_Reflectors",
            "TerminalTab_Info_GravGens", "TerminalTab_Info_VirtualMass", "TerminalTab_Info_Triangles",
            "TerminalTab_Info_GridMassFull", "TerminalTab_Info_GridMassDry"
        };

        private FieldInfo _pageField;
        private FieldInfo _gridField;

        private bool _disabled;
        private bool _unknownListLogged;
        private int _countdown;
        private MyGuiControlBase _lastRow;
        private string _lastToolTip;

        private readonly List<MyCubeGrid> _grids = new List<MyCubeGrid>();
        private readonly long[] _values = new long[(int)Row.Shapes];

        public void Init(object gameInstance)
        {
            try
            {
                Type controller = typeof(MyGuiScreenTerminal).Assembly
                    .GetType("Sandbox.Game.Gui.MyTerminalInfoController", true);
                _pageField = Field(controller, "m_infoPage");
                _gridField = Field(controller, "m_grid");
                Log("Loaded");
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        public void Update()
        {
            if (_disabled)
                return;

            if (!MyGuiScreenTerminal.IsOpen)
            {
                _lastRow = null;
                return;
            }

            try
            {
                var page = _pageField.GetValue(null) as MyGuiControlTabPage;
                var grid = _gridField.GetValue(null) as MyCubeGrid;

                // Without a grid the game lists the block limits of the player instead.
                if (page == null || grid?.Physics == null || grid.MarkedForClose)
                    return;

                var list = page.Controls.GetControlByName("InfoList") as MyGuiControlList;
                if (list == null || list.Controls.Count == 0)
                    return;

                // The game creates new rows on every change, they have to be corrected at once.
                MyGuiControlBase firstRow = list.Controls[0];
                bool isNew = !ReferenceEquals(firstRow, _lastRow);
                if (!isNew && --_countdown > 0)
                    return;

                _lastRow = firstRow;
                _countdown = RefreshInterval;
                if (isNew)
                    _lastToolTip = null;

                if (IsGridInfo(list))
                    ShowShip(grid, list);
            }
            catch (Exception e)
            {
                Disable(e);
            }
        }

        public void Dispose()
        {
        }

        /// <summary>Checks that the rows are the expected ones, so that no value ends up in a wrong row.</summary>
        private bool IsGridInfo(MyGuiControlList list)
        {
            bool known = list.Controls.Count == (int)Row.Count;
            for (int i = 0; known && i < (int)Row.Shapes; i++)
            {
                known = list.Controls[i] is MyGuiControlLabel label && label.Text != null &&
                        label.Text.StartsWith(Prefix(i), StringComparison.Ordinal);
            }

            if (!known && !_unknownListLogged)
            {
                _unknownListLogged = true;
                Log("The info list has an unknown layout and is left unchanged");
            }
            return known;
        }

        private void ShowShip(MyCubeGrid grid, MyGuiControlList list)
        {
            CollectShipGrids(grid);
            Array.Clear(_values, 0, _values.Length);
            foreach (MyCubeGrid part in _grids)
                AddCounts(part);

            // Same calculation as the game, which uses GridLinkTypeEnum.Physical and
            // therefore includes all ships connected by connectors and landing gears,
            // also through a station. The station itself is skipped, static grids have no mass.
            grid.GetCurrentMass(out float dry, out float full, GridLinkTypeEnum.Mechanical);
            _values[(int)Row.MassFull] = (long)Math.Round(full);
            _values[(int)Row.MassDry] = (long)Math.Round(dry);

            for (int i = 0; i < _values.Length; i++)
            {
                var label = (MyGuiControlLabel)list.Controls[i];
                string text = Prefix(i) + Format(_values[i]);
                if (label.Text != text)
                    label.Text = text;
            }

            string toolTip;
            if (grid.IsStatic)
            {
                toolTip = GetStationToolTip();
            }
            else
            {
                grid.GetCurrentMass(out float dryAll, out float fullAll, GridLinkTypeEnum.Physical);
                toolTip = GetToolTip(Format((long)Math.Round(fullAll)), Format((long)Math.Round(dryAll)));
            }

            if (toolTip != _lastToolTip)
            {
                _lastToolTip = toolTip;
                list.Controls[(int)Row.MassFull].SetToolTip(toolTip);
                list.Controls[(int)Row.MassDry].SetToolTip(toolTip);
            }

            _grids.Clear();
        }

        private void CollectShipGrids(MyCubeGrid grid)
        {
            _grids.Clear();
            var group = MyCubeGridGroups.Static?.Mechanical.GetGroup(grid);
            if (group != null)
            {
                foreach (var node in group.Nodes)
                {
                    if (node.NodeData != null && !node.NodeData.MarkedForClose)
                        _grids.Add(node.NodeData);
                }
            }

            if (!_grids.Contains(grid))
                _grids.Add(grid);
        }

        /// <summary>Counts like the game does for its single grid.</summary>
        private void AddCounts(MyCubeGrid grid)
        {
            HashSet<MySlimBlock> blocks = grid.GetBlocks();
            Add(Row.Blocks, blocks.Count);
            Add(Row.NonArmor, grid.Hierarchy.Children.Count);
            Add(Row.Pcu, grid.BlocksPCU);
            Add(Row.Thrusters, grid.Components.Get<MyEntityThrustComponent>()?.ThrustCount ?? 0);
            Add(Row.Reflectors, grid.GridSystems.ReflectorLightSystem.ReflectorCount);
            Add(Row.Conveyors, grid.GridSystems.ConveyorSystem.ConveyorEndpointBlocks.Count);

            foreach (KeyValuePair<MyObjectBuilderType, int> counter in grid.BlocksCounters)
            {
                if (counter.Key == typeof(MyObjectBuilder_InteriorLight))
                    Add(Row.Lights, counter.Value);
                else if (counter.Key == typeof(MyObjectBuilder_GravityGenerator))
                    Add(Row.GravityGenerators, counter.Value);
                else if (counter.Key == typeof(MyObjectBuilder_VirtualMass))
                    Add(Row.VirtualMass, counter.Value);
            }

            foreach (MySlimBlock block in blocks)
            {
                if (block.FatBlock is IMyConveyorSegmentBlock)
                    Add(Row.Conveyors, 1);
                Add(Row.Triangles, block.FatBlock?.Model?.GetTrianglesCount() ?? 0);
            }

            if (grid.RenderData == null)
                return;
            foreach (var cell in grid.RenderData.Cells)
            {
                foreach (var part in cell.Value.CubeParts)
                    Add(Row.Triangles, part.Key.Model?.GetTrianglesCount() ?? 0);
            }
        }

        private void Add(Row row, int value)
        {
            _values[(int)row] += value;
        }

        private static string Prefix(int row)
        {
            string key = TextKeys[row];
            return key == null ? "PCU: " : MyTexts.GetString(MyStringId.GetOrCompute(key));
        }

        /// <summary>The game separates thousands with a comma in every language.</summary>
        private static string Format(long value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        /// <summary>The game always returns a mass of 0 for a static grid.</summary>
        private static string GetStationToolTip()
        {
            return MySandboxGame.Config?.Language == MyLanguagesEnum.German
                ? "Station: Das Spiel berechnet für feststehende\nKonstruktionen keine Masse."
                : "Station: the game does not calculate a mass\nfor static grids.";
        }

        private static string GetToolTip(string fullAll, string dryAll)
        {
            if (MySandboxGame.Config?.Language == MyLanguagesEnum.German)
            {
                return "Nur dieses Schiff, mit Rotoren, Kolben und Scharnieren.\n" +
                       "Mit allen verbundenen Schiffen, ohne Stationen:\n" +
                       "Gesamtmasse: " + fullAll + "\nTrockenmasse: " + dryAll;
            }

            return "This ship only, including rotors, pistons and hinges.\n" +
                   "With all connected ships, without stations:\n" +
                   "Total mass: " + fullAll + "\nDry mass: " + dryAll;
        }

        private static FieldInfo Field(Type type, string name)
        {
            return type.GetField(name, Any) ?? throw new MissingFieldException(type.Name, name);
        }

        /// <summary>Turns the plugin off instead of crashing the game, for example after a game update.</summary>
        private void Disable(Exception e)
        {
            _disabled = true;
            Log("Disabled because of an error: " + e);
        }

        private static void Log(string text)
        {
            MyLog.Default?.WriteLineAndConsole("[ShipInfo] " + text);
        }
    }
}
