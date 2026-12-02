// three.js materials and textures in C#.
// Where the web game patched shaders (onBeforeCompile / ShaderMaterial), set `material.shader` to the name of a
// Unity shader in Resources/Shaders and put the values it needs in `material.uniforms`.
// Pure C#: nothing from UnityEngine in this file.
using System;
using System.Collections.Generic;

public static partial class THREE
{
    // ---------------------------------------------------------------- textures
    /// <summary>Pixels for a texture. Rows run top to bottom, 4 bytes per pixel (R, G, B, A), straight alpha.</summary>
    public interface IImageSource
    {
        int width { get; }
        int height { get; }
        /// <summary>Goes up when the pixels change.</summary>
        int version { get; }
        byte[] getRGBA();
    }
    public class RawImage : IImageSource
    {
        public int w, h; public byte[] rgba; public int ver;
        public RawImage(int w, int h, byte[] rgba = null) { this.w = w; this.h = h; this.rgba = rgba ?? new byte[w * h * 4]; }
        public int width { get { return w; } }
        public int height { get { return h; } }
        public int version { get { return ver; } }
        public byte[] getRGBA() { return rgba; }
    }
    /// <summary>A PNG or JPEG file held in memory; it is decoded the first time its pixels are needed.</summary>
    public class EncodedImage : IImageSource
    {
        public byte[] bytes; public string mimeType; RawImage decoded;
        public EncodedImage(byte[] bytes, string mimeType = "image/png") { this.bytes = bytes; this.mimeType = mimeType; }
        RawImage get()
        {
            if (decoded == null)
            {
                decoded = Platform.decodeImage != null ? Platform.decodeImage(bytes) : null;
                if (decoded == null) decoded = new RawImage(1, 1, new byte[] { 255, 0, 255, 255 });
            }
            return decoded;
        }
        public int width { get { return get().w; } }
        public int height { get { return get().h; } }
        public int version { get { return 0; } }
        public byte[] getRGBA() { return get().rgba; }
    }
    /// <summary>Things only the Unity side can do, plugged in at start-up.</summary>
    public static class Platform
    {
        /// <summary>Decode PNG/JPEG bytes to RGBA (rows top to bottom).</summary>
        public static Func<byte[], RawImage> decodeImage;
    }

    public class Texture
    {
        public string uuid = MathUtils.generateUUID();
        public string name = "";
        public IImageSource image;
        public int wrapS = ClampToEdgeWrapping, wrapT = ClampToEdgeWrapping;
        public int magFilter = LinearFilter, minFilter = LinearMipmapLinearFilter;
        /// <summary>THREE.SRGBColorSpace for colour pictures; "" (NoColorSpace) means the numbers are used as they are.</summary>
        public string colorSpace = NoColorSpace;
        /// <summary>true (default): the picture's bottom row is v = 0. glTF textures use false.</summary>
        public bool flipY = true;
        public bool generateMipmaps = true;
        public double anisotropy = 1;
        /// <summary>Which uv set the texture reads (three.js `channel`; 0 = `uv`). Kept so ported code can copy it; the Unity shaders use uv 0.</summary>
        public int channel = 0;
        public Vector2 repeat = new Vector2(1, 1), offset = new Vector2(0, 0);
        public Dictionary<string, object> userData = new Dictionary<string, object>();
        public int version;
        public bool needsUpdate { get { return false; } set { if (value) version++; } }
        /// <summary>Renderer cache slot. Not for game code.</summary>
        public object _gpu;
        public Texture(IImageSource image = null) { this.image = image; }
        public virtual Texture clone() { return new Texture().copy(this); }
        public Texture copy(Texture s)
        {
            name = s.name; image = s.image; wrapS = s.wrapS; wrapT = s.wrapT; magFilter = s.magFilter; minFilter = s.minFilter; colorSpace = s.colorSpace;
            flipY = s.flipY; generateMipmaps = s.generateMipmaps; anisotropy = s.anisotropy; channel = s.channel; repeat.copy(s.repeat); offset.copy(s.offset);
            userData = new Dictionary<string, object>(s.userData); version++;
            return this;
        }
        public void dispose() { }
    }
    public class CanvasTexture : Texture
    {
        public CanvasTexture(IImageSource canvas) : base(canvas) { needsUpdate = true; }
    }

    // ---------------------------------------------------------------- uniforms
    public interface IUniform { object boxed { get; } }
    /// <summary>A named shader value: Uniform&lt;double&gt;, Uniform&lt;Vector2&gt;, Uniform&lt;Vector3&gt;, Uniform&lt;Color&gt;, Uniform&lt;Texture&gt;.</summary>
    public class Uniform<T> : IUniform
    {
        public T value;
        public Uniform() { }
        public Uniform(T value) { this.value = value; }
        public object boxed { get { return value; } }
    }

    // ---------------------------------------------------------------- materials
    /// <summary>
    /// The options object of a three.js material constructor. Only what you set is applied.
    ///   new THREE.MeshStandardMaterial(new THREE.MaterialParameters { color = "#8b6a3e", flatShading = true })
    /// JS spread `{ a, ...extra }` becomes  new THREE.MaterialParameters { a = .. }.with(extra)
    /// </summary>
    public class MaterialParameters
    {
        public string name;
        public ColorRepresentation color, emissive;
        public Texture map, emissiveMap, normalMap, roughnessMap, metalnessMap, alphaMap;
        public double? emissiveIntensity, metalness, roughness, opacity, alphaTest, envMapIntensity, size, rotation;
        public double? clearcoat, clearcoatRoughness, transmission, thickness, ior;
        public bool? transparent, flatShading, vertexColors, depthWrite, depthTest, toneMapped, fog, sizeAttenuation, wireframe, visible;
        public int? side, blending;
        /// <summary>three.js bumpMap / bumpScale (hair strands in anime.ts). Kept as data; the Unity shaders do not use them.</summary>
        public Texture bumpMap; public double? bumpScale;
        /// <summary>A copy of this with everything set in `extra` laid over it.</summary>
        public MaterialParameters with(MaterialParameters e)
        {
            var p = (MaterialParameters)MemberwiseClone();
            if (e == null) return p;
            if (e.name != null) p.name = e.name;
            if (e.color.isSet) p.color = e.color; if (e.emissive.isSet) p.emissive = e.emissive;
            if (e.map != null) p.map = e.map; if (e.emissiveMap != null) p.emissiveMap = e.emissiveMap; if (e.normalMap != null) p.normalMap = e.normalMap;
            if (e.roughnessMap != null) p.roughnessMap = e.roughnessMap; if (e.metalnessMap != null) p.metalnessMap = e.metalnessMap; if (e.alphaMap != null) p.alphaMap = e.alphaMap;
            p.emissiveIntensity = e.emissiveIntensity ?? p.emissiveIntensity; p.metalness = e.metalness ?? p.metalness; p.roughness = e.roughness ?? p.roughness;
            p.opacity = e.opacity ?? p.opacity; p.alphaTest = e.alphaTest ?? p.alphaTest; p.envMapIntensity = e.envMapIntensity ?? p.envMapIntensity;
            p.size = e.size ?? p.size; p.rotation = e.rotation ?? p.rotation; p.clearcoat = e.clearcoat ?? p.clearcoat; p.clearcoatRoughness = e.clearcoatRoughness ?? p.clearcoatRoughness;
            p.transmission = e.transmission ?? p.transmission; p.thickness = e.thickness ?? p.thickness; p.ior = e.ior ?? p.ior;
            p.transparent = e.transparent ?? p.transparent; p.flatShading = e.flatShading ?? p.flatShading; p.vertexColors = e.vertexColors ?? p.vertexColors;
            p.depthWrite = e.depthWrite ?? p.depthWrite; p.depthTest = e.depthTest ?? p.depthTest; p.toneMapped = e.toneMapped ?? p.toneMapped; p.fog = e.fog ?? p.fog;
            p.sizeAttenuation = e.sizeAttenuation ?? p.sizeAttenuation; p.wireframe = e.wireframe ?? p.wireframe; p.visible = e.visible ?? p.visible;
            p.side = e.side ?? p.side; p.blending = e.blending ?? p.blending;
            if (e.bumpMap != null) p.bumpMap = e.bumpMap; p.bumpScale = e.bumpScale ?? p.bumpScale;
            return p;
        }
    }

    public class Material
    {
        public string uuid = MathUtils.generateUUID();
        public string name = "";
        public string type = "Material";
        public Dictionary<string, object> userData = new Dictionary<string, object>();
        public Color color = new Color(1, 1, 1);
        public Texture map;
        public bool transparent;
        public double opacity = 1;
        public int side = FrontSide;
        public bool depthWrite = true, depthTest = true;
        public int blending = NormalBlending;
        public double alphaTest;
        public bool visible = true;
        public bool fog = true;
        public bool toneMapped = true;
        public bool vertexColors;
        public bool flatShading;
        public bool wireframe;
        public int version;
        public bool needsUpdate { get { return false; } set { if (value) version++; } }
        /// <summary>Name of the Unity shader to use instead of the default for this material type (see Resources/Shaders).</summary>
        public string shader;
        /// <summary>Extra values for that shader, by property name (without the leading underscore).</summary>
        public Dictionary<string, IUniform> uniforms;
        /// <summary>Renderer cache slot. Not for game code.</summary>
        public object _gpu;

        public virtual void setValues(MaterialParameters p)
        {
            if (p == null) return;
            if (p.name != null) name = p.name;
            if (p.color.isSet) color.set(p.color);
            if (p.map != null) map = p.map;
            transparent = p.transparent ?? transparent; opacity = p.opacity ?? opacity; side = p.side ?? side;
            depthWrite = p.depthWrite ?? depthWrite; depthTest = p.depthTest ?? depthTest; blending = p.blending ?? blending;
            alphaTest = p.alphaTest ?? alphaTest; visible = p.visible ?? visible; fog = p.fog ?? fog; toneMapped = p.toneMapped ?? toneMapped;
            vertexColors = p.vertexColors ?? vertexColors; flatShading = p.flatShading ?? flatShading; wireframe = p.wireframe ?? wireframe;
        }
        public Material clone() { return _new().copy(this); }
        protected virtual Material _new() { return new Material(); }
        public virtual Material copy(Material s)
        {
            name = s.name; type = s.type; color.copy(s.color); map = s.map; transparent = s.transparent; opacity = s.opacity; side = s.side;
            depthWrite = s.depthWrite; depthTest = s.depthTest; blending = s.blending; alphaTest = s.alphaTest; visible = s.visible; fog = s.fog;
            toneMapped = s.toneMapped; vertexColors = s.vertexColors; flatShading = s.flatShading; wireframe = s.wireframe;
            shader = s.shader;
            uniforms = s.uniforms != null ? new Dictionary<string, IUniform>(s.uniforms) : null;
            userData = new Dictionary<string, object>(s.userData);
            version++;
            return this;
        }
        public void dispose() { }
    }

    public class MeshBasicMaterial : Material
    {
        public MeshBasicMaterial(MaterialParameters p = null) { type = "MeshBasicMaterial"; setValues(p); }
        protected override Material _new() { return new MeshBasicMaterial(); }
    }

    public class MeshStandardMaterial : Material
    {
        public Color emissive = new Color(0, 0, 0);
        public double emissiveIntensity = 1;
        public Texture emissiveMap;
        public double metalness = 0, roughness = 1;
        public double envMapIntensity = 1;
        /// <summary>Kept so ported code can clear them; the Unity shaders do not use these maps.</summary>
        public Texture normalMap, roughnessMap, metalnessMap, alphaMap, aoMap;
        public Texture bumpMap; public double bumpScale = 1;
        public MeshStandardMaterial(MaterialParameters p = null) { type = "MeshStandardMaterial"; setValues(p); }
        protected override Material _new() { return new MeshStandardMaterial(); }
        public override void setValues(MaterialParameters p)
        {
            base.setValues(p);
            if (p == null) return;
            if (p.emissive.isSet) emissive.set(p.emissive);
            if (p.emissiveMap != null) emissiveMap = p.emissiveMap;
            if (p.normalMap != null) normalMap = p.normalMap; if (p.roughnessMap != null) roughnessMap = p.roughnessMap;
            if (p.metalnessMap != null) metalnessMap = p.metalnessMap; if (p.alphaMap != null) alphaMap = p.alphaMap;
            emissiveIntensity = p.emissiveIntensity ?? emissiveIntensity; metalness = p.metalness ?? metalness; roughness = p.roughness ?? roughness;
            envMapIntensity = p.envMapIntensity ?? envMapIntensity;
            if (p.bumpMap != null) bumpMap = p.bumpMap; bumpScale = p.bumpScale ?? bumpScale;
        }
        public override Material copy(Material src)
        {
            base.copy(src);
            var s = src as MeshStandardMaterial;
            if (s != null)
            {
                emissive.copy(s.emissive); emissiveIntensity = s.emissiveIntensity; emissiveMap = s.emissiveMap; metalness = s.metalness; roughness = s.roughness;
                envMapIntensity = s.envMapIntensity; normalMap = s.normalMap; roughnessMap = s.roughnessMap; metalnessMap = s.metalnessMap; alphaMap = s.alphaMap; aoMap = s.aoMap;
                bumpMap = s.bumpMap; bumpScale = s.bumpScale;
            }
            return this;
        }
    }

    public class MeshPhysicalMaterial : MeshStandardMaterial
    {
        public double clearcoat, clearcoatRoughness, transmission, thickness, ior = 1.5;
        public MeshPhysicalMaterial(MaterialParameters p = null) : base(null) { type = "MeshPhysicalMaterial"; setValues(p); }
        protected override Material _new() { return new MeshPhysicalMaterial(); }
        public override void setValues(MaterialParameters p)
        {
            base.setValues(p);
            if (p == null) return;
            clearcoat = p.clearcoat ?? clearcoat; clearcoatRoughness = p.clearcoatRoughness ?? clearcoatRoughness;
            transmission = p.transmission ?? transmission; thickness = p.thickness ?? thickness; ior = p.ior ?? ior;
        }
        public override Material copy(Material src)
        {
            base.copy(src);
            var s = src as MeshPhysicalMaterial;
            if (s != null) { clearcoat = s.clearcoat; clearcoatRoughness = s.clearcoatRoughness; transmission = s.transmission; thickness = s.thickness; ior = s.ior; }
            return this;
        }
    }

    public class SpriteMaterial : Material
    {
        public double rotation; public bool sizeAttenuation = true;
        public SpriteMaterial(MaterialParameters p = null) { type = "SpriteMaterial"; transparent = true; setValues(p); if (p != null) { rotation = p.rotation ?? rotation; sizeAttenuation = p.sizeAttenuation ?? sizeAttenuation; } }
        protected override Material _new() { return new SpriteMaterial(); }
        public override Material copy(Material src)
        {
            base.copy(src); var s = src as SpriteMaterial; if (s != null) { rotation = s.rotation; sizeAttenuation = s.sizeAttenuation; } return this;
        }
    }

    public class PointsMaterial : Material
    {
        /// <summary>Point size: in screen pixels when sizeAttenuation is false, in world units when true.</summary>
        public double size = 1; public bool sizeAttenuation = true;
        public PointsMaterial(MaterialParameters p = null) { type = "PointsMaterial"; setValues(p); if (p != null) { size = p.size ?? size; sizeAttenuation = p.sizeAttenuation ?? sizeAttenuation; } }
        protected override Material _new() { return new PointsMaterial(); }
        public override Material copy(Material src)
        {
            base.copy(src); var s = src as PointsMaterial; if (s != null) { size = s.size; sizeAttenuation = s.sizeAttenuation; } return this;
        }
    }

    /// <summary>
    /// A material drawn by a hand-written Unity shader. `shaderName` is the shader's name (for example "Embervale/Sky");
    /// the GLSL of the web version lives there, rewritten for Unity.
    /// </summary>
    public class ShaderMaterial : Material
    {
        public ShaderMaterial(string shaderName, MaterialParameters p = null)
        {
            type = "ShaderMaterial"; shader = shaderName; uniforms = new Dictionary<string, IUniform>(); setValues(p);
        }
        protected override Material _new() { return new ShaderMaterial(shader); }
    }
}
