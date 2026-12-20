using System;
using UnityEngine;

namespace Sonosthesia.Instrument.Layout
{
    /// <summary>
    /// The five descriptions that ship (plan D15): key, bar, string, pad and drum head. Each is a
    /// primitive with a kind of contact and a contact profile; a layout takes a copy, which it may
    /// change. With no material, an element keeps its primitive's and is coloured by its degree.
    /// </summary>
    public static class ElementTemplates
    {
        public const string Key = "key", Bar = "bar", String = "string", Pad = "pad", DrumHead = "drum head";

        /// <summary>The five names, in the order the Editor offers them.</summary>
        public static readonly string[] Names = { Key, Bar, String, Pad, DrumHead };

        /// <summary>A new copy of a shipped template, or null for a name that is not one.</summary>
        public static ElementTemplate Make(string name) => name switch
        {
            Key => new ElementTemplate
            {
                name = Key, shape = TemplateShape.Cube, contact = ContactKind.Touch,
                size = new Vector3(0.022f, 0.02f, 0.14f), sharpness = 0.35f, hardness = 0.55f,
            },
            Bar => new ElementTemplate
            {
                name = Bar, shape = TemplateShape.Cube, contact = ContactKind.Collision,
                size = new Vector3(0.05f, 0.025f, 0.32f), sharpness = 0.55f, hardness = 0.8f,
            },
            String => new ElementTemplate
            {
                name = String, shape = TemplateShape.Cylinder, contact = ContactKind.Touch,
                size = new Vector3(0.006f, 0.3f, 0.006f), sharpness = 0.6f, hardness = 0.7f,
            },
            Pad => new ElementTemplate
            {
                name = Pad, shape = TemplateShape.Cube, contact = ContactKind.Touch,
                size = new Vector3(0.06f, 0.015f, 0.06f), sharpness = 0.2f, hardness = 0.3f,
            },
            DrumHead => new ElementTemplate
            {
                name = DrumHead, shape = TemplateShape.Cylinder, contact = ContactKind.Collision,
                size = new Vector3(0.3f, 0.06f, 0.3f), sharpness = 0.3f, hardness = 0.45f,
            },
            _ => null,
        };

        /// <summary>A shipped template under another name, with another size (a kick is a large drum head).</summary>
        public static ElementTemplate Make(string name, string renamed, Vector3 size)
        {
            ElementTemplate made = Make(name) ?? throw new ArgumentException($"'{name}' is not a shipped template.", nameof(name));
            made.name = renamed;
            made.size = size;
            return made;
        }
    }
}
