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

public class ModelsOptionsValidator : AbstractValidator<ModelsOptions>
{
    public ModelsOptionsValidator()
    {
        RuleFor(x => x.GuidelineUrl).NotEmpty().WithMessage("Models:GuidelineUrl (the Guideline Service in the environment) is required");
        RuleFor(x => x.OntologyUrl).NotEmpty().WithMessage("Models:OntologyUrl (the Ontology Service in the environment) is required");
    }
}
