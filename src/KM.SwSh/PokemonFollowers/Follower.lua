-- SPDX-License-Identifier: GPL-3.0-only
-- Build with 64-bit little-endian Lua 5.3. The enclosing chunk provides _ENV.
-- lua5.3 -e 'local f=assert(io.open("Follower.luac","wb")); f:write(string.dump(dofile("Follower.lua"),true):sub(35)); f:close()'
return function(class, env, fast)
    local p = class.prototype
    local init, update, finish, position, pop = p.F7, p.F9, p.Fb, p.Fa, p.F6E
    local owner, tick = nil, 0

    local function settled(self)
        local prev = self.kmOrigin
        local angle = self.kmYaw
        self.kmOrigin = self.F2e:Clone()
        self.kmYaw = self.F2g.Y
        local still = false
        if prev and angle == self.kmYaw then
            prev:Sub(self.F2e)
            still = prev:Length() < 0.1
        end
        self.kmSteady = still and self.kmSteady + 1 or 0
        if prev and not still then self.kmMoved = true end
        -- The run-to-idle blend keeps control of the arms after position settles.
        -- Wait it out before requesting either ball motion, even if the stick is held.
        local hold = self.kmMoved and 8 or 2
        -- Active followers tick every frame. Hidden ones tick every other frame.
        if self.kmOut then hold = 2 * hold end
        if self.kmSteady < (fast and 2 * hold or hold) then return false end
        self.kmOrigin, self.kmMoved = nil, nil
        return true
    end

    -- A negative radius encodes a transient model tint for the patched follower only.
    -- The field model command consumes RGB in quarter units, with alpha fixed at one.
    local function tint(actor, r, g, b)
        actor:SetEventCollisionR(-512 - (r + 256 * g + 65536 * b) / 16384)
    end
    local function hide(self)
        local actor = self.F1M
        actor:MoveStop()
        actor:SetCollisionR(0)
        actor:SetEventCollisionR(0)
        actor:SetVisible(false)
        if self.kmGlow or self.kmRecall then
            tint(actor, 4, 4, 4)
            self.kmGlow = nil
            actor:SetEnableGroundRaycast(true)
            actor:SetScale(self.F2l)
        end
        self.kmOrigin, self.kmMoved = nil, nil
        self.kmRecall, self.kmStart, self.kmHand, self.kmCry, self.kmArc = nil, nil, nil, nil, nil
        -- Keep the hidden actor inside the player's active field cell.
        actor:SetPosition(env.fromcpp.Field.GetPlayerPos())
        self.kmOut = false
        self.kmRelease = nil
    end

    -- Prevent the DLC initializer from sending out the lead automatically.
    p.F6E = function(self, refresh)
        if self.kmOut then return pop(self, refresh) end
        return false
    end

    p.F7 = function(self, active)
        self.kmOut = false
        self.kmRelease = nil
        self.kmToken = {}
        self.kmSeen, self.kmMissed = tick, 0
        init(self, active)
        -- Large unscaled models can fill the fixed route camera and block
        -- narrow doors. Respect explicit scale settings from Behavior.
        if self.F27 > 48 and self.F1M:GetReactionParam2() <= 0 then
            local scale = 48 / self.F27
            self.F20 = scale
            self.F2l.X, self.F2l.Y, self.F2l.Z = scale, scale, scale
            self.F1M:SetScale(env.fromcpp.Vector3.Create(scale, scale, scale))
            self.F27 = 48
            self.F6c = self.F27 * self.F6x + 50 + self.F6z
            self.F6b = self.F6c * 2
            self.F26 = self.F6c + 45
        end
        hide(self)
    end

    p.F9 = function(self)
        local field = env.fromcpp.Field
        -- 0x4B4 returns the debounced choice for this play session.
        local wanted = field.IsPlayerRideBicycleType(0x4B4)

        -- Returning from a menu can show every streamed party model again.
        -- Keep parked actors hidden even while waiting to place the lead.
        if not self.kmOut then self.F1M:SetVisible(false) end

        -- Neighbouring routes stream in before the old one leaves. Keep a
        -- single follower even when several spawners are ticking. Only store
        -- a token, never an actor pointer that could outlive its zone.
        if owner and owner ~= self.kmToken then
            self.kmMissed = self.kmSeen == tick and self.kmMissed + 1 or 0
            self.kmSeen = tick
            if self.kmMissed < 3 then
                if self.kmOut then hide(self) end
                self.F1M:SetPosition(field.GetPlayerPos())
                return
            end
        end
        owner, tick = self.kmToken, tick + 1
        self.kmMissed = 0

        local actor = self.F1M
        -- Use the trainer's raised ball as the destination. Freeze AI and
        -- collisions until retraction finishes, even on another quick press.
        if self.kmRecall then
            local frame = self.kmRecall + (fast and 1 or 2)
            self.kmRecall = frame
            if frame == 18 then tint(actor, 2, 15, 65) end
            if frame == 24 then
                tint(actor, 3, 24, 127)
                -- Terrain following would pin the return path to the floor.
                actor:SetEnableGroundRaycast(false)
                actor:StartPopEffect()
            end
            if frame >= 44 then
                hide(self)
            elseif frame >= 24 then
                local t = (frame - 24) / 20
                -- The silhouette collapses in the initial flash. Only a speck
                -- of light should cross the gap between the ring and the ball.
                local collapse = 1 - t * 2.5
                if collapse < 0 then collapse = 0 end
                local size = (1 - t) * (0.18 + 0.82 * collapse * collapse)
                local scale = self.F2l:Clone()
                scale:Mul(size)
                actor:SetScale(scale)
                local here = self.kmHand:Clone()
                here:Sub(self.kmStart)
                local u = t * (0.6 + 0.4 * t)
                here:Mul(u)
                local arc = self.kmArc:Clone()
                arc:Mul(4 * u * (1 - u))
                here:Add(arc)
                here:Add(self.kmStart)
                actor:SetPosition(here)
            end
            return
        end
        if not wanted then
            if self.kmOut and field.IsPlayerRideBicycleType(0x4B7) then
                self:F2w()
                if not settled(self) or not field.IsPlayerRideBicycleType(0x4B5) then return end
                local theta = self.F2g.Y * env.math.pi / 180
                local sin, cos = env.math.sin(theta), env.math.cos(theta)
                self.kmHand = self.F2e:Clone()
                self.kmHand:Add(env.fromcpp.Vector3.Create(49*sin - 18*cos, 114, 49*cos + 18*sin))
                self.kmStart = actor:GetPosition():Clone()
                -- Lift the spark above the ring. For a follower behind the
                -- trainer, curve around the nearer shoulder before reaching
                -- the raised ball. The forward control point is at hand depth.
                local dx, dz = self.kmStart.X - self.F2e.X, self.kmStart.Z - self.F2e.Z
                local depth = dx * sin + dz * cos
                local bend, advance = 0, 0
                if depth < 0 then
                    bend = dz * sin - dx * cos < -20 and -90 or 70
                    advance = (49 - depth) / 4
                end
                self.kmArc = env.fromcpp.Vector3.Create(advance*sin - bend*cos, 42, advance*cos + bend*sin)
                self.kmRecall, self.kmCry = 0, nil
                actor:MoveStop()
                actor:SetCollisionR(0)
                actor:SetEventCollisionR(0)
            elseif self.kmRelease or self.kmOut then
                field.IsPlayerRideBicycleType(0x4B6)
                hide(self)
            else
                self.kmOrigin, self.kmMoved = nil, nil
                if field.IsPlayerRideBicycleType(0x4B7) then field.IsPlayerRideBicycleType(0x4B6) end
                actor:SetPosition(field.GetPlayerPos())
            end
            return
        end
        -- If a second press cancels a recall while settling, keep the actor out.
        if self.kmOut then self.kmOrigin, self.kmMoved = nil, nil end
        if self.kmRelease then
            self.kmRelease = self.kmRelease - 1
            if self.kmRelease > 0 then return end
            self.kmRelease = nil
            self:F2w()
            local gap = self.F6c
            self.F6c = -150
            -- F6E places the follower and resets its path. Intercept only the
            -- manual pop so a failed release is silent and other field sounds
            -- still use the native actor. Restore it before F6E refreshes AI.
            self.F1M = {
                PredictHitWall = function(_, point, radius) return actor:PredictHitWall(point, radius) end,
                SetPosition = function(_, point) actor:SetPosition(point) end,
                StartPopEffect = function() actor:StartPopEffect() end,
                PlaySe = function()
                    self.F1M = actor
                    actor:PlaySeCommon("kme_send_297928524")
                end
            }
            local placed = pop(self, true)
            self.F1M = actor
            self.F6c = gap
            if not placed then hide(self) return end
            -- The native wait state otherwise restores the previous idle position.
            self.F6m = self.F6o:Clone()
            self.kmGlow = 0
            self.kmCry = fast and 4 or 2
        elseif not self.kmOut then
            if field.IsPlayerRideBicycleType(2) and not self:F6F() then return end
            self:F2w()
            if field.IsPlayerRideBicycleType(0x4B7) then
                if not settled(self) then return end
                local theta = self.F2g.Y * env.math.pi / 180
                local spot = self.F2e:Clone()
                local delta = env.fromcpp.Vector3.Create(env.math.sin(theta), 0, env.math.cos(theta))
                delta:Mul(150)
                spot:Add(delta)
                if actor:PredictHitWall(spot, self.F27 + 20) then
                    -- Cancel this request instead of throwing later when the path clears.
                    field.IsPlayerRideBicycleType(0x4B6)
                    return
                end
                if not field.IsPlayerRideBicycleType(0x4B5) then return end
                -- Follower AI updates every other field frame. Release near motion frame 26.
                self.kmRelease = fast and 14 or 7
                actor:SetCollisionR(0)
                actor:SetEventCollisionR(0)
                return
            elseif not pop(self, true) then return end
        end
        if not self.kmOut then
            actor:SetCollisionR(self.F27)
            actor:SetEventCollisionR(self.F26)
            actor:SetVisible(true)
            self.kmOut = true
        end
        -- Keep the built-in recovery for blocked paths, scaled to the actor.
        self.F6a = env.math.max(750, self.F6c * 3)
        update(self)
        if self.kmGlow then
            local frame = self.kmGlow
            local scale = self.F2l:Clone()
            scale:Mul(env.math.min(1, 0.12 + 0.075 * frame))
            actor:SetScale(scale)
            if frame == 0 then tint(actor, 3, 24, 127) end
            if frame == 14 then tint(actor, 2, 15, 65) end
            if frame >= 22 then
                tint(actor, 4, 4, 4)
                self.kmGlow = nil
            else
                self.kmGlow = frame + (fast and 1 or 2)
            end
        end
        -- Play the actual party actor's voice once, after the pop has made
        -- it visible. Streaming a route or recovering a stuck actor is silent.
        if self.kmCry then
            self.kmCry = self.kmCry - 1
            if self.kmCry == 0 then
                self.kmCry = nil
                actor:PlayVoice(0)
            end
        end
    end

    p.Fb = function(self)
        if self.kmOut and not self.kmRecall then finish(self) end
    end

    p.Fa = function(self)
        if not self.kmOut or self.kmRecall then return end
        position(self)
        local field, actor = env.fromcpp.Field, self.F1M
        if field.IsPlayerRideBicycleType(2) or actor:IsWallHit() then return end
        -- Preserve native steering, near-player spacing, and terrain height.
        -- Supplement slow movement only after leaving the running radius.
        local here = actor:GetPosition():Clone()
        local delta = field.GetPlayerPos():Clone()
        delta:Sub(here)
        delta.Y = 0
        local distance = delta:Length()
        local gap = distance - self.F6b
        if gap <= 0 then return end
        local step = env.math.min(24, gap * 0.12) * (fast and 0.5 or 1)
        delta:Mul(step / distance)
        here:Add(delta)
        if not actor:PredictHitWall(here, self.F27 + 20) then
            actor:SetPosition(here)
        end
    end
end
