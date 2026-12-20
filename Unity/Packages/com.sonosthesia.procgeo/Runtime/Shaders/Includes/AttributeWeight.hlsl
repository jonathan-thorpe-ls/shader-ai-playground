#ifndef SONOSTHESIA_PROCGEO_ATTRIBUTE_WEIGHT_INCLUDED
#define SONOSTHESIA_PROCGEO_ATTRIBUTE_WEIGHT_INCLUDED

// One definition of "weight from an attribute", shared by vertex deformers,
// channel effects, region deformers and shape masks. Bound by
// AttributeWeight.Bind on the C# side. The element is a vertex or a region,
// whichever domain the attribute is in; the caller indexes it.
//
// a = the attribute mapped to 0..1 by its range. Shapes (AttributeWeightShape):
//   Uniform  1
//   Band     1 at the position, 0 at a distance of the width (optionally wrapping)
//   Front    1 behind the position (a below it), 0 ahead, easing over the width
//   Ramp     a, or 1 - a when inverted
// The result is multiplied by the amount. A missing attribute is bound as a
// uniform shape with amount 0: weight 0 everywhere.

static const uint PG_WEIGHT_UNIFORM = 0;
static const uint PG_WEIGHT_BAND = 1;
static const uint PG_WEIGHT_FRONT = 2;
static const uint PG_WEIGHT_RAMP = 3;

StructuredBuffer<float> _WeightAttribute;
uint _WeightShape;
float _WeightMinimum;
float _WeightInverseRange;
float _WeightPosition;
float _WeightWidth;
uint _WeightLoop;
uint _WeightInvert;
float _WeightAmount;

float PG_WeightNormalised(uint element)
{
    return saturate((_WeightAttribute[element] - _WeightMinimum) * _WeightInverseRange);
}

// The shape at a normalised value, before the amount.
// One return each: Metal's translator warns of an uninitialized result after an early one.
float PG_WeightShapeAt(float a)
{
    float width = max(_WeightWidth, 1e-5);
    float separation = abs(a - _WeightPosition);
    if (_WeightLoop != 0)
        separation = min(separation, 1.0 - separation);
    float shape = 1.0 - smoothstep(0.0, width, separation);
    if (_WeightShape == PG_WEIGHT_UNIFORM)
        shape = 1.0;
    else if (_WeightShape == PG_WEIGHT_RAMP)
        shape = _WeightInvert != 0 ? 1.0 - a : a;
    else if (_WeightShape == PG_WEIGHT_FRONT)
        shape = 1.0 - smoothstep(_WeightPosition - width, _WeightPosition, a);
    return shape;
}

float PG_AttributeWeightShape(uint element)
{
    float shape = 1.0;
    if (_WeightShape != PG_WEIGHT_UNIFORM)
        shape = PG_WeightShapeAt(PG_WeightNormalised(element));
    return shape;
}

// The weight of an element, amount included.
float PG_AttributeWeight(uint element)
{
    return _WeightAmount * PG_AttributeWeightShape(element);
}

// The easing zone of a front or the flanks of a band: 1 half way through the
// zone, 0 outside it. Zero for the shapes that have no edge.
float PG_AttributeRim(uint element)
{
    float shape = PG_AttributeWeightShape(element);
    bool edged = _WeightShape == PG_WEIGHT_FRONT || _WeightShape == PG_WEIGHT_BAND;
    return edged ? _WeightAmount * 4.0 * shape * (1.0 - shape) : 0.0;
}

#endif
