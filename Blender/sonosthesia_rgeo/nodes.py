"""Geometry Nodes groups built from Python, and the fields they compute.

A node group is described here, in version-controlled code, and attached to
a model as a modifier; nothing is kept in a ``.blend``. Every group ends in
**Store Named Attribute** nodes that write ``_name`` attributes on the point
domain, so ``export.bake_modifiers`` makes them part of the mesh before the
point ids are stamped (Design §6.2), and the stock exporter carries them
(spike S5, phase 2 plan §6).

Field functions add one modifier each and return it::

    nodes.surface_distance(obj, sources="lowest")
    nodes.arrival_time(obj, sources={"lowest": 0.0, (12, 40): 0.4})
    nodes.flow_direction(obj, distance="SurfaceDistance")
    nodes.thickness(obj)
    nodes.sharpness(obj)
    nodes.guide_distance(obj, guide_object)
    nodes.blur(obj, "_mask", "SoftMask", iterations=8)

``measured_spec(obj, "SurfaceDistance")`` then reads the evaluated values and
returns the schema entry with the measured range, so that a Unity band maps
the real values to 0 to 1 without a hand-set range.

Sources, wherever a function takes them, are one of:

- ``"lowest"`` or ``"highest"``: the points within ``1e-4`` of the lowest or
  highest Z;
- the name of a vertex group or of a point attribute: points where it is
  above one half;
- a sequence of point indices.
"""

import bpy
import numpy as np

from . import attributes, schema

_EPSILON = 1e-6


class Tree:
    """A Geometry Nodes group with one geometry input and one geometry output.

    ``geometry`` is the socket the next geometry node reads; ``store`` moves
    it on. ``finish`` links it to the output.
    """

    def __init__(self, name):
        self.group = bpy.data.node_groups.new(name, "GeometryNodeTree")
        interface = self.group.interface
        interface.new_socket("Geometry", in_out="INPUT", socket_type="NodeSocketGeometry")
        interface.new_socket("Geometry", in_out="OUTPUT", socket_type="NodeSocketGeometry")
        self.input = self.group.nodes.new("NodeGroupInput")
        self.output = self.group.nodes.new("NodeGroupOutput")
        self.geometry = self.input.outputs["Geometry"]
        self._column = 0

    # -- building ---------------------------------------------------------

    def node(self, kind, inputs=None, **properties):
        """Add a node, set its properties, then its inputs (by name or index)."""
        node = self.group.nodes.new(kind)
        node.location = (200 * self._column, 0)
        self._column += 1
        for key, value in properties.items():
            setattr(node, key, value)
        for key, value in (inputs or {}).items():
            self.set(node.inputs[key], value)
        return node

    def set(self, socket, value):
        """Link a socket to ``value`` if it is a socket, otherwise set its default."""
        if isinstance(value, bpy.types.NodeSocket):
            self.group.links.new(value, socket)
        elif value is not None:
            socket.default_value = value

    def math(self, operation, a, b=None, c=None):
        node = self.node("ShaderNodeMath", operation=operation)
        for index, value in enumerate((a, b, c)):
            self.set(node.inputs[index], value)
        return node.outputs[0]

    def vector(self, operation, a, b=None, scale=None):
        """Vector math; returns the vector output, or the value output for
        operations that give a number (length, distance, dot product)."""
        node = self.node("ShaderNodeVectorMath", operation=operation)
        self.set(node.inputs[0], a)
        self.set(node.inputs[1], b)
        if scale is not None:
            self.set(node.inputs["Scale"], scale)
        scalar = operation in ("LENGTH", "DISTANCE", "DOT_PRODUCT")
        return node.outputs["Value" if scalar else "Vector"]

    def compare(self, operation, a, b, data_type="FLOAT"):
        node = self.node("FunctionNodeCompare", operation=operation, data_type=data_type)
        self.set(node.inputs[0], a)
        self.set(node.inputs[1], b)
        return node.outputs["Result"]

    def switch(self, condition, false, true, input_type="FLOAT"):
        node = self.node("GeometryNodeSwitch", input_type=input_type)
        self.set(node.inputs["Switch"], condition)
        self.set(node.inputs["False"], false)
        self.set(node.inputs["True"], true)
        return node.outputs["Output"]

    def position(self):
        return self.node("GeometryNodeInputPosition").outputs["Position"]

    def normal(self):
        return self.node("GeometryNodeInputNormal").outputs["Normal"]

    def named(self, name, data_type="FLOAT"):
        return self.node("GeometryNodeInputNamedAttribute", {"Name": name},
                         data_type=data_type).outputs["Attribute"]

    def statistic(self, field, output="Max"):
        """A statistic of a float field over the current geometry's points."""
        node = self.node("GeometryNodeAttributeStatistic", data_type="FLOAT", domain="POINT")
        self.set(node.inputs["Geometry"], self.geometry)
        self.set(node.inputs["Attribute"], field)
        return node.outputs[output]

    def on_domain(self, field, domain, data_type="FLOAT"):
        """Evaluate ``field`` on ``domain``; read from the point domain it is the mean
        over the elements around each point."""
        node = self.node("GeometryNodeFieldOnDomain", domain=domain, data_type=data_type)
        self.set(node.inputs["Value"], field)
        return node.outputs["Value"]

    def at_index(self, field, index, domain="POINT", data_type="FLOAT"):
        node = self.node("GeometryNodeFieldAtIndex", domain=domain, data_type=data_type)
        self.set(node.inputs["Value"], field)
        self.set(node.inputs["Index"], index)
        return node.outputs["Value"]

    def edge_length(self):
        edge = self.node("GeometryNodeInputMeshEdgeVertices")
        return self.vector("DISTANCE", edge.outputs["Position 1"], edge.outputs["Position 2"])

    def surface_distance(self, selection):
        """Shortest distance along edges to the selected points (a point field)."""
        node = self.node("GeometryNodeInputShortestEdgePaths")
        self.set(node.inputs["End Vertex"], selection)
        self.set(node.inputs["Edge Cost"], self.edge_length())
        return node.outputs["Total Cost"]

    def store(self, name, value, data_type="FLOAT", domain="POINT"):
        node = self.node("GeometryNodeStoreNamedAttribute", {"Name": name},
                         data_type=data_type, domain=domain)
        self.set(node.inputs["Geometry"], self.geometry)
        self.set(node.inputs["Value"], value)
        self.geometry = node.outputs["Geometry"]
        return node

    def finish(self):
        self.group.links.new(self.geometry, self.output.inputs["Geometry"])
        return self.group

    def attach(self, obj, name=None):
        """Finish the group and add it to ``obj`` as a Geometry Nodes modifier."""
        self.finish()
        modifier = obj.modifiers.new(name or self.group.name, "NODES")
        modifier.node_group = self.group
        return modifier


# -- sources ----------------------------------------------------------------

def _source(tree, obj, sources, index):
    """A boolean point field for a source description (see the module notes)."""
    if isinstance(sources, str) and sources in ("lowest", "highest"):
        z = tree.node("ShaderNodeSeparateXYZ", {"Vector": tree.position()}).outputs["Z"]
        if sources == "lowest":
            return tree.compare("LESS_EQUAL", z, tree.math("ADD", tree.statistic(z, "Min"), 1e-4))
        return tree.compare("GREATER_EQUAL", z, tree.math("SUBTRACT", tree.statistic(z, "Max"), 1e-4))
    if isinstance(sources, str):
        # Vertex groups read as attributes of the same name.
        return tree.compare("GREATER_THAN", tree.named(sources), 0.5)
    indices = np.asarray(sources, dtype=np.int64).ravel()
    if indices.size == 0:
        raise ValueError("A source needs at least one point.")
    if indices.min() < 0 or indices.max() >= len(obj.data.vertices):
        raise ValueError(f"Source points must lie in 0 to {len(obj.data.vertices) - 1}.")
    # No leading underscore: the exporter leaves it out, and export removes
    # nothing it does not have to.
    name = f"rgeo_source_{tree.group.name}_{index}"
    values = np.zeros(len(obj.data.vertices), dtype=np.float32)
    values[indices] = 1.0
    attributes.write(obj.data, name, values)
    return tree.compare("GREATER_THAN", tree.named(name), 0.5)


def _attribute_name(attribute_id):
    return schema.blender_name(attribute_id)


# -- fields -------------------------------------------------------------------

def surface_distance(obj, sources="lowest", attribute_id="SurfaceDistance"):
    """Distance along edges from the nearest source point, in metres.

    The same quantity as ``measures.edge_distance``: shortest paths over the
    mesh's edges, weighted by their length.
    """
    tree = Tree(f"rgeo_{attribute_id}")
    tree.store(_attribute_name(attribute_id), tree.surface_distance(_source(tree, obj, sources, 0)))
    return tree.attach(obj)


def arrival_time(obj, sources, speed=1.0, attribute_id="ArrivalTime"):
    """When a process spreading along the surface reaches each point, from 0 to 1.

    ``sources`` maps a source description to its start time in seconds. The
    process spreads at ``speed`` metres a second from each source once it has
    started; a point is reached by whichever source gets there first, and the
    times are divided by the latest so that they run from 0 to 1.
    """
    if not sources:
        raise ValueError("arrival_time needs at least one source.")
    if speed <= 0.0:
        raise ValueError("speed must be positive.")
    tree = Tree(f"rgeo_{attribute_id}")
    earliest = None
    for index, (source, start) in enumerate(sources.items()):
        distance = tree.surface_distance(_source(tree, obj, source, index))
        time = tree.math("MULTIPLY_ADD", distance, 1.0 / speed, float(start))
        earliest = time if earliest is None else tree.math("MINIMUM", earliest, time)
    latest = tree.math("MAXIMUM", tree.statistic(earliest, "Max"), _EPSILON)
    tree.store(_attribute_name(attribute_id), tree.math("DIVIDE", earliest, latest))
    return tree.attach(obj)


def flow_direction(obj, distance="SurfaceDistance", attribute_id="FlowDirection"):
    """The way a scalar point attribute increases along the surface: a unit vector.

    Each triangle has the gradient of the linear function through its three
    corner values, which lies in its plane; a point takes the mean over the
    triangles around it, projected on its tangent plane. On a field that is
    linear over a flat stretch this is exact. (A mean over edges is not: on a
    triangulated grid both diagonals at a point lean the same way, and the
    flow tilted by ten degrees on the fields fixture.) A point where the mean
    vanishes (a ridge of the field) gets a tangent of its own choosing, so
    every value has unit length.
    """
    tree = Tree(f"rgeo_{attribute_id}")
    field = tree.named(_attribute_name(distance)) if isinstance(distance, str) else distance

    def corner(sort_index):
        corners = tree.node("GeometryNodeCornersOfFace", {"Sort Index": sort_index})
        vertex = tree.node("GeometryNodeVertexOfCorner")
        tree.set(vertex.inputs["Corner Index"], corners.outputs["Corner Index"])
        index = vertex.outputs["Vertex Index"]
        return (tree.at_index(tree.position(), index, data_type="FLOAT_VECTOR"),
                tree.at_index(field, index))

    (p0, f0), (p1, f1), (p2, f2) = corner(0), corner(1), corner(2)
    e1, e2 = tree.vector("SUBTRACT", p1, p0), tree.vector("SUBTRACT", p2, p0)
    d1, d2 = tree.math("SUBTRACT", f1, f0), tree.math("SUBTRACT", f2, f0)
    e11 = tree.vector("DOT_PRODUCT", e1, e1)
    e22 = tree.vector("DOT_PRODUCT", e2, e2)
    e12 = tree.vector("DOT_PRODUCT", e1, e2)
    # g = a e1 + b e2 with g . e1 = d1 and g . e2 = d2.
    determinant = tree.math("MAXIMUM", tree.math("SUBTRACT", tree.math("MULTIPLY", e11, e22),
                                                 tree.math("MULTIPLY", e12, e12)), 1e-20)
    a = tree.math("DIVIDE", tree.math("SUBTRACT", tree.math("MULTIPLY", d1, e22),
                                      tree.math("MULTIPLY", d2, e12)), determinant)
    b = tree.math("DIVIDE", tree.math("SUBTRACT", tree.math("MULTIPLY", d2, e11),
                                      tree.math("MULTIPLY", d1, e12)), determinant)
    face_gradient = tree.vector("ADD", tree.vector("SCALE", e1, scale=a), tree.vector("SCALE", e2, scale=b))
    gradient = tree.on_domain(face_gradient, "FACE", "FLOAT_VECTOR")
    normal = tree.normal()
    tangent = tree.vector("SUBTRACT", gradient,
                          tree.vector("SCALE", normal, scale=tree.vector("DOT_PRODUCT", gradient, normal)))
    fallback = tree.vector("NORMALIZE", tree.vector("CROSS_PRODUCT", normal, (0.577, 0.577, 0.577)))
    usable = tree.compare("GREATER_THAN", tree.vector("LENGTH", tangent), 1e-9)
    tree.store(_attribute_name(attribute_id),
               tree.switch(usable, fallback, tree.vector("NORMALIZE", tangent), "VECTOR"),
               data_type="FLOAT_VECTOR")
    return tree.attach(obj)


def thickness(obj, attribute_id="Thickness", maximum=10.0):
    """How far a ray travels inside the model from each point, against its normal.

    Rays start a hair inside the surface so they do not hit their own face. A
    ray that leaves through no face (an open mesh) gives ``maximum``.
    """
    tree = Tree(f"rgeo_{attribute_id}")
    inward = tree.vector("SCALE", tree.normal(), scale=-1.0)
    start = tree.vector("ADD", tree.position(), tree.vector("SCALE", inward, scale=1e-4))
    ray = tree.node("GeometryNodeRaycast", data_type="FLOAT")
    tree.set(ray.inputs["Target Geometry"], tree.geometry)
    tree.set(ray.inputs["Source Position"], start)
    tree.set(ray.inputs["Ray Direction"], inward)
    tree.set(ray.inputs["Ray Length"], float(maximum))
    distance = tree.math("ADD", ray.outputs["Hit Distance"], 1e-4)
    tree.store(_attribute_name(attribute_id), tree.switch(ray.outputs["Is Hit"], float(maximum), distance))
    return tree.attach(obj)


def sharpness(obj, attribute_id="Sharpness"):
    """The mean unsigned angle, in radians, of the edges at each point."""
    tree = Tree(f"rgeo_{attribute_id}")
    angle = tree.node("GeometryNodeInputMeshEdgeAngle").outputs["Unsigned Angle"]
    tree.store(_attribute_name(attribute_id), tree.on_domain(angle, "EDGE"))
    return tree.attach(obj)


def guide_distance(obj, guide, attribute_id="GuideDistance", direction_id=None):
    """Distance from each point to the surface of another object, in metres.

    With ``direction_id``, also the unit direction from the point to the
    nearest place on the guide (kind ``direction``). The guide is read in
    the model's space, so keep both at the origin as the preflight requires.
    """
    tree = Tree(f"rgeo_{attribute_id}")
    info = tree.node("GeometryNodeObjectInfo", {"Object": guide}, transform_space="RELATIVE")
    proximity = tree.node("GeometryNodeProximity", target_element="FACES")
    tree.set(proximity.inputs["Geometry"], info.outputs["Geometry"])
    tree.set(proximity.inputs["Sample Position"], tree.position())
    tree.store(_attribute_name(attribute_id), proximity.outputs["Distance"])
    if direction_id:
        towards = tree.vector("SUBTRACT", proximity.outputs["Position"], tree.position())
        usable = tree.compare("GREATER_THAN", tree.vector("LENGTH", towards), 1e-9)
        tree.store(_attribute_name(direction_id),
                   tree.switch(usable, tree.normal(), tree.vector("NORMALIZE", towards), "VECTOR"),
                   data_type="FLOAT_VECTOR")
    return tree.attach(obj)


def blur(obj, source, attribute_id, iterations=4, face=False):
    """A mask softened over the surface: *Blur Attribute* of ``source``.

    ``source`` is a vertex group or a float point attribute, or with ``face``
    a float face attribute (read on points as the mean of the faces around
    each). Values stay between the source's own extremes.
    """
    tree = Tree(f"rgeo_{attribute_id}")
    value = tree.named(source)
    if face:
        value = tree.on_domain(value, "FACE")
    smooth = tree.node("GeometryNodeBlurAttribute", {"Iterations": int(iterations), "Weight": 1.0},
                       data_type="FLOAT")
    tree.set(smooth.inputs["Value"], value)
    tree.store(_attribute_name(attribute_id), smooth.outputs["Value"])
    return tree.attach(obj)


# -- reading the result -------------------------------------------------------

def evaluated(obj, attribute_id):
    """The values a field function wrote, read from the evaluated mesh (no bake)."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    mesh = obj.evaluated_get(depsgraph).to_mesh()
    try:
        return attributes.read(mesh, _attribute_name(attribute_id))
    finally:
        obj.evaluated_get(depsgraph).to_mesh_clear()


def measured_spec(obj, attribute_id, **overrides):
    """``schema.spec`` with the measured minimum and maximum as the declared range.

    A vector's range is left out (the schema declares one for data vectors).
    """
    entry = schema.spec(attribute_id, **overrides)
    if "range" in overrides:
        return entry
    values = evaluated(obj, attribute_id)
    if values.ndim == 1:
        entry["range"] = [float(values.min()), float(values.max())]
    return entry
