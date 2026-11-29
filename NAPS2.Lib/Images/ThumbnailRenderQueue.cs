using System.Threading;
using NAPS2.Remoting.Worker;
using NAPS2.Scan;

namespace NAPS2.Images;

// TODO: Write a bunch of tests for this class
public class ThumbnailRenderQueue : IDisposable
{
    private readonly ScanningContext _scanningContext;
    private readonly ThumbnailRenderer _thumbnailRenderer;
    private readonly AutoResetEvent _renderThumbnailsWaitHandle = new(false);
    private readonly ManualResetEvent _renderThumbnailsCompleteHandle = new(false);
    private int _thumbnailSize;
    private UiImageList? _imageList;
    private bool _started;
    private bool _disposed;

    public ThumbnailRenderQueue(ScanningContext scanningContext, ThumbnailRenderer thumbnailRenderer)
    {
        _scanningContext = scanningContext;
        _thumbnailRenderer = thumbnailRenderer;
    }

    public void SetThumbnailSize(int thumbnailSize)
    {
        if (thumbnailSize <= 0) throw new ArgumentException();
        lock (this)
        {
            _thumbnailSize = thumbnailSize;
        }
        BumpRenderThread();
    }

    public void StartRendering(UiImageList imageList)
    {
        lock (this)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ThumbnailRenderQueue));
            if (_started) throw new InvalidOperationException();
            if (_thumbnailSize == 0) throw new InvalidOperationException();
            _imageList = imageList;
            _started = true;
        }
        lock (_imageList)
        {
            _imageList.ImagesUpdated += ImageListUpdated;
            _imageList.ImagesThumbnailInvalidated += ImageListUpdated;
        }
        new Thread(RenderThumbnails).Start();
    }

    private void ImageListUpdated(object? sender, ImageListEventArgs args)
    {
        BumpRenderThread();
    }

    private void BumpRenderThread()
    {
        _renderThumbnailsCompleteHandle.Reset();
        _renderThumbnailsWaitHandle.Set();
    }

    /// <summary>
    /// For testing. Waits for pending renders to complete.
    /// </summary>
    public void WaitForRendering()
    {
        // TODO: Could also check GetNextThumbnailToRender in a loop (though that has some locking issues)
        _renderThumbnailsCompleteHandle.WaitOne();
    }

    private void RenderThumbnails()
    {
        // TODO: Make this run as async?
        // TODO: Verify WorkerFactory is not null? Or handle this better for tests?
        bool useWorker = PlatformCompat.System.RenderInWorker;
        WorkerContext? worker = null;
        try
        {
            worker = useWorker ? _scanningContext.CreateWorker(WorkerType.Native) : null;
        }
        catch (Exception e)
        {
            // Thumbnail rendering must not depend on the helper process being available. The
            // full image viewer renders in-process, so use that same renderer as a fallback.
            Log.ErrorException("Could not start the worker for thumbnail rendering; using local rendering", e);
        }
        var fallback = new ExpFallback(100, 60 * 1000);
        while (true)
        {
            // If the worker was dropped after a failure, try to get one back once per batch of
            // renders. Before, a dropped worker was never restored, so every later thumbnail
            // rendered locally for the rest of the session.
            if (useWorker && worker == null)
            {
                try
                {
                    worker = _scanningContext.CreateWorker(WorkerType.Native);
                }
                catch (Exception e)
                {
                    Log.ErrorException("Could not restart the worker for thumbnail rendering; using local rendering", e);
                }
            }
            int thumbnailSize;
            lock (this)
            {
                if (_disposed) break;
                thumbnailSize = _thumbnailSize;
            }
            try
            {
                UiImage? next;
                // TODO: What if thumbnail size updates in the middle here?
                while ((next = GetNextThumbnailToRender(thumbnailSize)) != null)
                {
                    if (!ThumbnailStillNeedsRendering(next, thumbnailSize))
                    {
                        continue;
                    }
                    using (var imageToRender = next.GetClonedImage())
                    {
                        IMemoryImage thumb;
                        if (worker != null)
                        {
                            try
                            {
                                thumb = RenderThumbnailWithWorker(worker, imageToRender, thumbnailSize);
                            }
                            catch (Exception e)
                            {
                                // A missing native dependency or a worker startup/IPC failure
                                // should not leave the list blank. Render this thumbnail locally;
                                // the next batch tries to restore the worker.
                                Log.ErrorException("Worker thumbnail rendering failed; using local rendering", e);
                                worker.Dispose();
                                worker = null;
                                thumb = _thumbnailRenderer.Render(imageToRender, thumbnailSize).Result;
                            }
                        }
                        else
                        {
                            thumb = _thumbnailRenderer.Render(imageToRender, thumbnailSize).Result;
                        }

                        if (!ThumbnailStillNeedsRendering(next, thumbnailSize))
                        {
                            thumb.Dispose();
                            continue;
                        }

                        next.SetThumbnail(thumb, imageToRender.TransformState);
                    }
                    fallback.Reset();
                }
            }
            catch (Exception e)
            {
                Log.ErrorException("Error rendering thumbnails", e);
                // Drop the worker; the top of the loop restarts it after the back-off below
                worker?.Dispose();
                worker = null;
                Thread.Sleep(fallback.Value);
                fallback.Increase();
                continue;
            }
            _renderThumbnailsCompleteHandle.Set();
            _renderThumbnailsWaitHandle.WaitOne();
        }
        worker?.Dispose();
    }

    private IMemoryImage RenderThumbnailWithWorker(WorkerContext worker, ProcessedImage imageToRender,
        int thumbnailSize)
    {
        var buffer = worker.Service.RenderThumbnail(_scanningContext.ImageContext, imageToRender, thumbnailSize);
        return _scanningContext.ImageContext.Load(new MemoryStream(buffer));
    }

    private bool ThumbnailStillNeedsRendering(UiImage next, int thumbnailSize)
    {
        lock (next)
        {
            return next.IsThumbnailDirty || next.GetThumbnailSize() != thumbnailSize;
        }
    }

    private UiImage? GetNextThumbnailToRender(int thumbnailSize)
    {
        List<UiImage> listCopy;
        lock (_imageList!)
        {
            listCopy = _imageList.Images.ToList();
        }
        // TODO: Lock the images?
        // TODO: Also double check this logic in general 
        // Look for images without thumbnails
        foreach (var img in listCopy)
        {
            if (img.GetThumbnailSize() == -1)
            {
                return img;
            }
        }
        // Look for images with dirty thumbnails
        foreach (var img in listCopy)
        {
            if (img.IsThumbnailDirty)
            {
                return img;
            }
        }
        // Look for images with mis-sized thumbnails
        foreach (var img in listCopy)
        {
            if (img.GetThumbnailSize() != thumbnailSize)
            {
                return img;
            }
        }
        // Nothing to render
        return null;
    }

    public void Dispose()
    {
        lock (this)
        {
            if (_disposed) return;
            _disposed = true;
            BumpRenderThread();
            if (_imageList != null)
            {
                lock (_imageList)
                {
                    _imageList.ImagesUpdated -= ImageListUpdated;
                    _imageList.ImagesThumbnailInvalidated -= ImageListUpdated;
                }
            }
        }
    }
}