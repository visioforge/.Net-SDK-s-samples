using System;
using System.Threading.Tasks;
using VisioForge.Core.MediaBlocks;
using VisioForge.Core.MediaBlocks.AudioRendering;
using VisioForge.Core.MediaBlocks.Sources;
using VisioForge.Core.MediaBlocks.VideoRendering;
using VisioForge.Core.Types;
using VisioForge.Core.Types.Events;
using VisioForge.Core.Types.X.Sources;

namespace RTSP_Camera_Wall_Demo
{
    /// <summary>
    /// One camera: its own pipeline, RTSPSourceBlock -> VideoRendererBlock (and AudioRendererBlock when audio is on).
    /// </summary>
    public class RTSPPlayEngine : IAsyncDisposable
    {
        private MediaBlocksPipeline _pipeline;
        private VideoRendererBlock _videoRenderer;
        private AudioRendererBlock _audioRenderer;
        private RTSPSourceBlock _source;
        private bool _disposed;

        public event EventHandler<ErrorsEventArgs> OnError;

        public RTSPPlayEngine(RTSPSourceSettings rtspSettings, IVideoView videoView)
        {
            _pipeline = new MediaBlocksPipeline();
            _pipeline.OnError += (s, e) => OnError?.Invoke(this, e);

            _source = new RTSPSourceBlock(rtspSettings);
            _videoRenderer = new VideoRendererBlock(_pipeline, videoView) { IsSync = false };
            _pipeline.Connect(_source.VideoOutput, _videoRenderer.Input);

            if (rtspSettings.AudioEnabled)
            {
                _audioRenderer = new AudioRendererBlock() { IsSync = false };
                _pipeline.Connect(_source.AudioOutput, _audioRenderer.Input);
            }
        }

        // Start the pipeline in paused state (used for synchronized start)
        public Task<bool> PreloadAsync() => _pipeline.StartAsync(true);

        // Start playing immediately (non-synchronized use)
        public Task<bool> StartAsync() => _pipeline.StartAsync();

        // Resume a pipeline that was preloaded
        public Task<bool> ResumeAsync() => _pipeline.ResumeAsync();

        public Task<bool> StopAsync() => _pipeline.StopAsync(true);

        public bool IsPaused() => _pipeline.State == PlaybackState.Pause;
        public bool IsStarted() => _pipeline.State == PlaybackState.Play;

        public async ValueTask DisposeAsync()
        {
            if (_disposed) return;
            _disposed = true;

            if (_pipeline != null)
            {
                await _pipeline.DisposeAsync();
                _pipeline = null;
            }

            _videoRenderer?.Dispose();
            _audioRenderer?.Dispose();
            _source?.Dispose();
        }
    }
}
