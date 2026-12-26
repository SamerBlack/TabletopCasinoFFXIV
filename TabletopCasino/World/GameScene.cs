using System;
using System.Numerics;
using System.Runtime.InteropServices;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Render;
using TerraFX.Interop.DirectX;
using TerraFX.Interop.Windows;
using GameDevice = FFXIVClientStructs.FFXIV.Client.Graphics.Kernel.Device;

namespace TabletopCasino.World;

// Reads what the renderer needs from the game: the camera, how far away things are, and where the menus are
public sealed unsafe class GameScene(ID3D11Device* device) : IDisposable
{
    private readonly ID3D11Device* device = device;
    private ID3D11Texture2D* depthTexture; // only compared; depthView keeps it alive
    private ID3D11ShaderResourceView* depthView;
    private ID3D11Texture2D* menuCopy;
    private ID3D11ShaderResourceView* menuView;

    // With upscaling the game keeps no usable record of where its menus are
    public bool Upscaled { get; private set; }

    public bool TryRead(bool useDepth, bool useMenus, out SceneInput scene)
    {
        scene = default;
        var game = GameDevice.Instance();
        var targets = RenderTargetManager.Instance();
        var control = Control.Instance();
        if (game == null || targets == null || control == null || game->SwapChain == null || game->SwapChain->BackBuffer == null)
            return false;
        var screen = (ID3D11Texture2D*)game->SwapChain->BackBuffer->D3D11Texture2D;
        var depth = targets->DepthStencil;
        if (screen == null || depth == null || depth->D3D11Texture2D == null || depth->AllocatedWidth == 0 || depth->AllocatedHeight == 0)
            return false;

        D3D11_TEXTURE2D_DESC desc;
        screen->GetDesc(&desc);
        if (desc.Width == 0 || desc.Height == 0)
            return false;

        scene.Width = (int)desc.Width;
        scene.Height = (int)desc.Height;
        scene.ViewProjection = *(Matrix4x4*)&control->ViewProjectionMatrix;
        Upscaled = depth->ActualWidth != desc.Width || depth->ActualHeight != desc.Height;

        if (useDepth)
        {
            ReadDepth((ID3D11Texture2D*)depth->D3D11Texture2D);
            scene.Depth = depthView;
            scene.DepthScale = new Vector2(depth->ActualWidth / (float)depth->AllocatedWidth, depth->ActualHeight / (float)depth->AllocatedHeight);
        }
        CopyScreen(screen, desc);
        scene.Screen = menuView;
        if (useMenus && !Upscaled)
            scene.MenuMask = menuView;
        return true;
    }

    private static DXGI_FORMAT Plain(DXGI_FORMAT format) => format switch
    {
        DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_R8G8B8A8_UNORM,
        DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_TYPELESS or DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM_SRGB => DXGI_FORMAT.DXGI_FORMAT_B8G8R8A8_UNORM,
        _ => format,
    };

    private void ReadDepth(ID3D11Texture2D* texture)
    {
        if (texture == depthTexture)
            return;
        Free(ref depthView);
        depthTexture = null;

        D3D11_TEXTURE2D_DESC desc;
        texture->GetDesc(&desc);
        var view = new D3D11_SHADER_RESOURCE_VIEW_DESC
        {
            Format = desc.Format switch
            {
                DXGI_FORMAT.DXGI_FORMAT_R24G8_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R24_UNORM_X8_TYPELESS,
                DXGI_FORMAT.DXGI_FORMAT_R32G8X24_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT_X8X24_TYPELESS,
                DXGI_FORMAT.DXGI_FORMAT_R32_TYPELESS => DXGI_FORMAT.DXGI_FORMAT_R32_FLOAT,
                _ => throw new NotSupportedException($"Unexpected depth format {desc.Format}"),
            },
            ViewDimension = D3D_SRV_DIMENSION.D3D11_SRV_DIMENSION_TEXTURE2D,
        };
        view.Texture2D.MipLevels = 1;
        fixed (ID3D11ShaderResourceView** p = &depthView)
            Marshal.ThrowExceptionForHR(device->CreateShaderResourceView((ID3D11Resource*)texture, &view, p));
        depthTexture = texture;
    }

    // The screen can't be read while it is being drawn to, so this works on a copy
    private void CopyScreen(ID3D11Texture2D* screen, D3D11_TEXTURE2D_DESC desc)
    {
        var format = Plain(desc.Format);
        D3D11_TEXTURE2D_DESC old = default;
        if (menuCopy != null)
            menuCopy->GetDesc(&old);
        if (old.Width != desc.Width || old.Height != desc.Height || old.Format != format)
        {
            Free(ref menuView);
            Free(ref menuCopy);
            desc.Format = format;
            desc.BindFlags = (uint)D3D11_BIND_FLAG.D3D11_BIND_SHADER_RESOURCE;
            desc.Usage = D3D11_USAGE.D3D11_USAGE_DEFAULT;
            desc.CPUAccessFlags = 0;
            desc.MiscFlags = 0;
            fixed (ID3D11Texture2D** p = &menuCopy)
                Marshal.ThrowExceptionForHR(device->CreateTexture2D(&desc, null, p));
            fixed (ID3D11ShaderResourceView** p = &menuView)
                Marshal.ThrowExceptionForHR(device->CreateShaderResourceView((ID3D11Resource*)menuCopy, null, p));
        }
        ID3D11DeviceContext* context;
        device->GetImmediateContext(&context);
        context->CopyResource((ID3D11Resource*)menuCopy, (ID3D11Resource*)screen);
        context->Release();
    }

    private static void Free<T>(ref T* thing) where T : unmanaged
    {
        if (thing != null)
            ((IUnknown*)thing)->Release();
        thing = null;
    }

    public void Dispose()
    {
        Free(ref depthView);
        Free(ref menuView);
        Free(ref menuCopy);
        depthTexture = null;
    }
}
