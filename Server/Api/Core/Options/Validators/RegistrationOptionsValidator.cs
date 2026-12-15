// Copyright (c) 2025 Ekkodale GmbH. All rights reserved.
//
// This file is part of the gaeco platform system.
//
// Use of this file is governed by the terms of the license
// in LICENSE.md at the root of this repository.
// Unauthorized copying, modification, distribution, or use of this file,
// via any medium, is strictly prohibited except as expressly permitted
// under that license.

using FluentValidation;

namespace Gaeco.PlatformConfig.Api.Core.Options.Validators;

public class RegistrationOptionsValidator : AbstractValidator<RegistrationOptions>
{
    public RegistrationOptionsValidator()
    {
        RuleFor(x => x.Key).NotEmpty().WithMessage("Registration:Key (the key the AppOrchestrator sends as X-Platform-Key) is required");
    }
}
