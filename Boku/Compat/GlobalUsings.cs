// PORT: MonoGame 3.8.6 added Microsoft.Xna.Framework.Input.KeyboardInput, which collides with Boku.Common.KeyboardInput
// wherever both namespaces are imported. The game always means its own class.
global using KeyboardInput = Boku.Common.KeyboardInput;
