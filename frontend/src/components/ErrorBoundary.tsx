import { Component, type ErrorInfo, type ReactNode } from 'react';

interface State {
  hasError: boolean;
  message: string;
}

export class ErrorBoundary extends Component<{ children: ReactNode }, State> {
  state: State = { hasError: false, message: '' };

  static getDerivedStateFromError(error: Error): State {
    return { hasError: true, message: error.message };
  }

  componentDidCatch(error: Error, info: ErrorInfo) {
    console.error('Unhandled UI error:', error, info);
  }

  render() {
    if (this.state.hasError) {
      return (
        <div className="state-box" style={{ maxWidth: 520, margin: '80px auto' }}>
          <h3>Unexpected interface error</h3>
          <p style={{ marginTop: 6, fontSize: 12.5 }}>{this.state.message || 'Please reload the page to recover.'}</p>
          <button
            type="button"
            className="btn btn-primary"
            style={{ marginTop: 14 }}
            onClick={() => window.location.reload()}
          >
            Reload RiskOps
          </button>
        </div>
      );
    }
    return this.props.children;
  }
}
