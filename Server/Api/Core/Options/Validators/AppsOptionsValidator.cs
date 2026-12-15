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

public class AppsOptionsValidator : AbstractValidator<AppsOptions>
{
    public AppsOptionsValidator(IHostEnvironment environment)
    {
        When(x => x.CreateMissingClients, () =>
        {
            RuleFor(x => x.CreateMissingClients)
                .Must(_ => environment.IsDevelopment())
                .WithMessage("Apps:CreateMissingClients creates clients without a deployment and is allowed only in Development.");
        });
    }
}
