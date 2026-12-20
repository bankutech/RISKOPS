import { Component, type ErrorInfo, type ReactNode } from 'react';

interface State {
  hasError: boolean;
  message: string;
  copied: boolean;
}

export class ErrorBoundary extends Component<{ children: ReactNode }, State> {
  state: State = { hasError: false, message: '', copied: false };

  static getDerivedStateFromError(error: Error): Partial<State> {
    return { hasError: true, message: error.message, copied: false };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('Unhandled UI error:', error, info);
  }

  render() {
    if (this.state.hasError) {
      return (
        <div className="state-box" style={{ maxWidth: 520, margin: '80px auto' }}>
          <h3>Unexpected interface error</h3>
          <p style={{ marginTop: 6, fontSize: 12.5 }}>{this.state.message || 'Please reload or return to Overview to recover.'}</p>
          <div style={{ display: 'flex', justifyContent: 'center', gap: 8, marginTop: 14, flexWrap: 'wrap' }}>
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                window.location.href = '/';
              }}
            >
              Return to Overview
            </button>
            <button
              type="button"
              className="btn"
              onClick={() => window.location.reload()}
            >
              Reload Page
            </button>
            {this.state.message && (
              <button
                type="button"
                className="btn"
                onClick={() => {
                  void navigator.clipboard?.writeText(this.state.message)
                    .then(() => this.setState({ copied: true }))
                    .catch(() => {});
                }}
              >
                {this.state.copied ? 'Error Copied' : 'Copy Error'}
              </button>
            )}
          </div>
        </div>
      );
    }
    return this.props.children;
  }
}
