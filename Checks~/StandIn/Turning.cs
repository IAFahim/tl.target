namespace Unity.Mathematics
{
    public static partial class math
    {
        public static quaternion inverse(quaternion q) => new quaternion(-q.value.x, -q.value.y, -q.value.z, q.value.w);

        public static float3 mul(quaternion q, float3 v)
        {
            var axis = new float3(q.value.x, q.value.y, q.value.z);
            var t = cross(axis, v) * 2f;
            return v + t * q.value.w + cross(axis, t);
        }

        public static quaternion mul(quaternion a, quaternion b) => new quaternion(
            a.value.w * b.value.x + a.value.x * b.value.w + a.value.y * b.value.z - a.value.z * b.value.y,
            a.value.w * b.value.y - a.value.x * b.value.z + a.value.y * b.value.w + a.value.z * b.value.x,
            a.value.w * b.value.z + a.value.x * b.value.y - a.value.y * b.value.x + a.value.z * b.value.w,
            a.value.w * b.value.w - a.value.x * b.value.x - a.value.y * b.value.y - a.value.z * b.value.z);
    }
}
