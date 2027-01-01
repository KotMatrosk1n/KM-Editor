-- SPDX-License-Identifier: GPL-3.0-only
-- Build with 64-bit little-endian Lua 5.3. The enclosing chunk provides _ENV.
-- lua5.3 -e 'local f=assert(io.open("Follower.luac","wb")); f:write(string.dump(dofile("Follower.lua"),true):sub(35)); f:close()'
return function(class, env, fast)
    local p = class.prototype
    local init, update, finish, position, pop = p.F7, p.F9, p.Fb, p.Fa, p.F6E
    local owner, tick = nil, 0

    local function hide(self)
        local actor = self.F1M
        actor:MoveStop()
        actor:SetCollisionR(0)
        actor:SetEventCollisionR(0)
        actor:SetVisible(false)
        -- Keep the hidden actor inside the player's active field cell.
        actor:SetPosition(env.fromcpp.Field.GetPlayerPos())
        self.kmOut = false
    end

    -- Prevent the DLC initializer from sending out the lead automatically.
    p.F6E = function(self, refresh)
        if self.kmOut then return pop(self, refresh) end
        return false
    end

    p.F7 = function(self, active)
        self.kmOut = false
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
        if not wanted then
            if self.kmOut then
                actor:StartPopEffect()
                hide(self)
            else
                actor:SetPosition(field.GetPlayerPos())
            end
            return
        end
        if not self.kmOut then
            if field.IsPlayerRideBicycleType(2) and not self:F6F() then return end
            self:F2w()
            -- Retry on the next update if there is no clear space behind the player.
            if not pop(self, true) then return end
            actor:SetCollisionR(self.F27)
            actor:SetEventCollisionR(self.F26)
            actor:SetVisible(true)
            self.kmOut = true
        end
        -- Keep the built-in recovery for blocked paths, scaled to the actor.
        self.F6a = env.math.max(750, self.F6c * 3)
        update(self)
    end

    p.Fb = function(self)
        if self.kmOut then finish(self) end
    end

    p.Fa = function(self)
        if not self.kmOut then return end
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
