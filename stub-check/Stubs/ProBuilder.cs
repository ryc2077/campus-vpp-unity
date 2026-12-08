// ProBuilder 桩：仅供本地编译检查。
using UnityEngine;

namespace UnityEngine.ProBuilder
{
    public enum ShapeType
    {
        Cube, Cylinder, Sphere, Cone, Plane, Prism, Stair, Door, Arch,
        Torus, Icosahedron, Sprite, Pipe, Custom
    }

    public enum PivotLocation { Center, FirstVertex, Top, Bottom }

    public class ProBuilderMesh : MonoBehaviour
    {
        public static ProBuilderMesh CreateShape(ShapeType shape, PivotLocation pivot) => new ProBuilderMesh();
        public void ToMesh() { }
        public void Refresh() { }
    }
}
