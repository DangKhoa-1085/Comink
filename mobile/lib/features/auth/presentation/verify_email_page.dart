import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../core/i18n/app_localizations.dart';
import '../../../core/network/api_exception.dart';
import '../../../core/network/providers.dart';
import '../data/session_controller.dart';
import '../../profile/data/profile_providers.dart';

/// Màn hình xác minh email bằng mã xác minh gửi từ hệ thống (`/verify-email`).
class VerifyEmailPage extends ConsumerStatefulWidget {
  const VerifyEmailPage({super.key, this.initialUserId, this.initialToken});

  final String? initialUserId;
  final String? initialToken;

  @override
  ConsumerState<VerifyEmailPage> createState() => _VerifyEmailPageState();
}

class _VerifyEmailPageState extends ConsumerState<VerifyEmailPage> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _userIdController;
  late final TextEditingController _tokenController;
  bool _submitting = false;
  bool _resending = false;
  bool _verified = false;
  String? _errorCode;

  @override
  void initState() {
    super.initState();
    final meId = ref.read(sessionControllerProvider).user?.id ?? '';
    _userIdController = TextEditingController(
      text: (widget.initialUserId?.isNotEmpty ?? false) ? widget.initialUserId! : meId,
    );
    _tokenController = TextEditingController(text: widget.initialToken ?? '');
  }

  @override
  void dispose() {
    _userIdController.dispose();
    _tokenController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (_submitting || !(_formKey.currentState?.validate() ?? false)) {
      return;
    }

    FocusScope.of(context).unfocus();
    setState(() {
      _submitting = true;
      _errorCode = null;
    });

    try {
      await ref.read(apiClientProvider).post(
        '/api/auth/verify-email',
        data: {
          'userId': _userIdController.text.trim(),
          'token': _tokenController.text.trim(),
        },
      );
      ref.invalidate(myProfileProvider);
      if (mounted) {
        setState(() => _verified = true);
      }
    } on ApiException catch (error) {
      if (mounted) {
        setState(() => _errorCode = error.code);
      }
    } finally {
      if (mounted) {
        setState(() => _submitting = false);
      }
    }
  }

  Future<void> _resend() async {
    final l10n = AppLocalizations.of(context);
    final messenger = ScaffoldMessenger.of(context);
    setState(() => _resending = true);
    try {
      await ref.read(apiClientProvider).post('/api/auth/resend-verification');
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.t('auth_resend_sent'))));
      }
    } on ApiException catch (error) {
      if (mounted) {
        messenger.showSnackBar(SnackBar(content: Text(l10n.error(error.code))));
      }
    } finally {
      if (mounted) {
        setState(() => _resending = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final l10n = AppLocalizations.of(context);
    final colors = Theme.of(context).colorScheme;
    final session = ref.watch(sessionControllerProvider);

    return Scaffold(
      appBar: AppBar(
        title: Text(l10n.t('auth_verify_email_title')),
        leading: IconButton(
          onPressed: () =>
              session.isAuthenticated ? context.pop() : context.go('/login'),
          icon: const Icon(Icons.arrow_back),
        ),
      ),
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            padding: const EdgeInsets.all(24),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 440),
              child: Card(
                child: Padding(
                  padding: const EdgeInsets.all(20),
                  child: Form(
                    key: _formKey,
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.stretch,
                      children: [
                        Icon(Icons.mark_email_read_outlined, size: 48, color: colors.primary),
                        const SizedBox(height: 12),
                        Text(
                          l10n.t('auth_verify_email_subtitle'),
                          textAlign: TextAlign.center,
                          style: TextStyle(color: colors.onSurfaceVariant),
                        ),
                        const SizedBox(height: 16),
                        if ((widget.initialUserId ?? '').isEmpty && !session.isAuthenticated)
                          Padding(
                            padding: const EdgeInsets.only(bottom: 12),
                            child: TextFormField(
                              controller: _userIdController,
                              decoration: const InputDecoration(
                                labelText: 'User ID',
                                prefixIcon: Icon(Icons.badge_outlined),
                              ),
                              validator: (v) => (v == null || v.trim().isEmpty)
                                  ? l10n.t('validation_required')
                                  : null,
                            ),
                          ),
                        TextFormField(
                          controller: _tokenController,
                          textInputAction: TextInputAction.done,
                          onFieldSubmitted: (_) => _submit(),
                          decoration: InputDecoration(
                            labelText: l10n.t('auth_verify_token'),
                            prefixIcon: const Icon(Icons.verified_outlined),
                          ),
                          validator: (v) => (v == null || v.trim().isEmpty)
                              ? l10n.t('validation_required')
                              : null,
                        ),
                        if (_errorCode != null) ...[
                          const SizedBox(height: 12),
                          Container(
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: colors.errorContainer,
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Text(
                              l10n.error(_errorCode),
                              style: TextStyle(color: colors.onErrorContainer),
                            ),
                          ),
                        ],
                        if (_verified) ...[
                          const SizedBox(height: 12),
                          Container(
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: colors.primaryContainer,
                              borderRadius: BorderRadius.circular(12),
                            ),
                            child: Text(
                              l10n.t('auth_verify_success'),
                              style: TextStyle(color: colors.onPrimaryContainer),
                            ),
                          ),
                        ],
                        const SizedBox(height: 20),
                        FilledButton(
                          style: FilledButton.styleFrom(
                            minimumSize: const Size.fromHeight(48),
                          ),
                          onPressed: _submitting ? null : _submit,
                          child: _submitting
                              ? const SizedBox(
                                  height: 18,
                                  width: 18,
                                  child: CircularProgressIndicator(strokeWidth: 2),
                                )
                              : Text(l10n.t('auth_verify_submit')),
                        ),
                        if (session.isAuthenticated) ...[
                          const SizedBox(height: 8),
                          OutlinedButton(
                            onPressed: _resending ? null : _resend,
                            child: Text(l10n.t('auth_resend_verification')),
                          ),
                        ],
                      ],
                    ),
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
